using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Flows;
using Stangent.Graph;
using Stangent.Spec.Pages;
using Stangent.Spec.Groups;
using Stangent.Spec.Tests;
using Stangent.Tickets.Feature;
using Stangent.Tickets.Proof;
using TestCases = Stangent.Spec.Tests.TestCases;

namespace Stangent.Tickets.Fix;

/// <summary>Runs a few tests of one target, each <c>times</c> times, in a checkout (the area's worktree). Tests use a fake;
/// stangent runs them through <see cref="BugProof"/>'s runner (build once, then each test by name).</summary>
public interface IFillRunner
{
    Task<List<List<JsonObject>>> RunAsync(StangentRepo repo, string runsDir, TestTarget target, IReadOnlyList<(string File, string Name)> tests, int times, CancellationToken ct);
}

/// <summary>The real runner: <see cref="BugProof"/>'s, any assertion line in the test's file.</summary>
public sealed class ShellFillRunner(ICommandRunner runner) : IFillRunner
{
    public Task<List<List<JsonObject>>> RunAsync(StangentRepo repo, string runsDir, TestTarget target, IReadOnlyList<(string File, string Name)> tests, int times, CancellationToken ct) =>
        BugProof.RunTests(repo, runsDir, target, [.. tests.Select(t => new BugProof.TestToRun(t.File, t.Name, BugProof.AnyLine))], runner, times, ct);
}

/// <summary>
/// Phase 5 layer 7 (D485 (4), D492 (2), D525): gap-filling tests. D60's three parts: <c>tests fill</c> picks per area the paths
/// no test proves (❌, then 🟡) that code can switch off (D497–D499, D522), most important first, at most <c>--max</c>; makes
/// the area's branch <c>stangent/tests-&lt;slug&gt;</c> in a worktree as <c>fix start</c> does; <c>stangent-test-writer</c> in gap
/// mode writes one test per path there; <c>tests fill-check</c> keeps a test only when it names one listed path, sits in a file
/// a target runs, changes no existing test or file (D447), mocks nothing in an integration file, passes three runs today
/// (D477) and fails with its path switched off (layer 2's switch). One retry; a test failing twice is dropped with its file.
/// Kept tests are committed on the area's branch with their <c>checks</c> verdicts in <c>checked.json</c>; nothing is pushed
/// (D347); a developer reads them in <c>/stangent:tests</c> and merges the branch in their own pull request.
/// </summary>
public static class TestFill
{
    public const string Writer = AcceptanceTests.Writer;
    public const string OutputSchema = "tests-fill-output.v1.json";
    public const string Instructions = "tests-fill-writer.md";
    /// <summary>D525: <c>--max-cost none</c>'s cap, and the estimate's top per area.</summary>
    public const double DefaultUsd = 4.0;
    /// <summary>D525 (3): paths per area per run at most, by default.</summary>
    public const int DefaultMax = 8;
    /// <summary>D477: runs on today's code a kept test must pass.</summary>
    public const int RunsToday = 3;
    /// <summary>D535 (3): one call per area writes up to <see cref="DefaultMax"/> tests, each built and run; its turns.</summary>
    public const int MaxTurns = 80;
    /// <summary>D525 (2): the words a path that gets no test is listed with.</summary>
    public const string NoTestWords = "no test written: nothing code can switch off to prove it";
    const string InputFile = "input.md", OutputFile = "output.json";
    static readonly StringComparer O = StringComparer.Ordinal;

    public static string RunDir(string root) => Path.Combine(root, ".stangent", "tests-fill");
    public static string AreaDir(string root, string slug) => Path.Combine(RunDir(root), slug);
    public static string Worktree(string root, string slug) => Path.Combine(AreaDir(root, slug), "worktree");
    public static string Branch(string slug) => "stangent/tests-" + slug;
    static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    // ---- picking ----------------------------------------------------------------------------------------------------------

    /// <summary>One path to write a test for: where code switches it off (<see cref="SwitchFile"/> edited as
    /// <see cref="SwitchOff.Switched"/> does), what it is, and the classes that run it today.</summary>
    public sealed record Gap(string Kind, string Place, string File, int Line, string Flow, string FlowName, string Name, string What, string Code,
        Condition Condition, string SwitchKind, string SwitchFile, string Mark, string Group, string? Words, IReadOnlyList<string> Runs)
    {
        public string Id { get; init; } = "";
    }

    /// <summary>A path that gets no test, with why (D525 (2)).</summary>
    public sealed record NoTest(string Place, string FlowName, string Name, string Mark, string Why);

    public const string ExitKind = "exit", ChangeKind = "change";
    /// <summary>D525 (3): the order of groups within an area.</summary>
    public const string Locked = "🔒", MainGroup = "main", OwnGroup = "own", SharedGroup = "shared";
    static readonly string[] Groups = [Locked, MainGroup, OwnGroup, SharedGroup];
    static int Tier(string mark) => mark switch { "none" => 0, "runs" => 1, _ => 2 };

    /// <summary>
    /// D525 (2, 3): one area's paths, most important first. Candidates are ❌ (<c>none</c>), then 🟡 (<c>runs</c>, then
    /// <c>read</c>: a check only read is no proof, D534); each kept only where code can switch it off now (an exit by
    /// <see cref="SwitchOff.Switched"/>, a main path by skipping its first change step no class checks yet), and not where a
    /// switch was seen not to compile. Order: the 🔒 list, each flow's main path, its own exits, shared checks last; within a
    /// group ❌ before 🟡, and a grouped "N ways" line's first way before any line's second. D773: before all that, the rules the PM
    /// marked critical, then important; one marked not needed is listed with no test. <paramref name="markedOnly"/>: behaviours here only
    /// for such a mark. A place goes to the first area
    /// that has it (<paramref name="taken"/>, so a shared check is written once for the app). The rest of a ❌ or 🟡 path (role
    /// rules included, D518) is listed with why. Ids P1… in order; <paramref name="max"/> picked, the others counted as left.
    /// </summary>
    public static (List<Gap> Picked, List<NoTest> NoTest, int Left) Pick(string root, TestPages.TestMap map, TestPages.AreaRow area, TestChecks? checks,
        HashSet<string> taken, int max, Func<TestPages.FlowRow, TestPages.PathRow, string?>? words = null, IReadOnlySet<string>? markedOnly = null)
    {
        var byPlace = (checks?.Items ?? []).GroupBy(v => $"{v.File}:{v.Line}").ToDictionary(g => g.Key, g => g.ToList(), O);
        var texts = new Dictionary<string, string?>(O);
        string? Text(string f) => texts.TryGetValue(f, out var t) ? t : texts[f] = File.Exists(Path.Combine(root, f)) ? File.ReadAllText(Path.Combine(root, f)) : null;
        var found = new List<(Gap Gap, int Call, int Group, int Tier, int Way, int FlowIndex)>();
        var none = new List<NoTest>();
        for (var fi = 0; fi < area.Flows.Count; fi++)
        {
            var f = area.Flows[fi];
            JsonObject? json = null;
            JsonObject Json() => json ??= Stangent.Flows.FlowFiles.Load(root, f.File)!;
            var ways = new Dictionary<(string, string), int>();
            foreach (var (place, name, _) in TestPages.MarkedGuards(root, map, f)) none.Add(new NoTest(place, f.Name, name, "unmeasured", NoTestWords + " (a guard in the code, which no test run measures)"));
            foreach (var p in f.Paths)
            {
                // D773: the PM's priority on this rule: not needed gets no test; in a behaviour here only for a marked rule, the others wait.
                var call = TestPages.RuleCall(map, f, p);
                if (markedOnly?.Contains(f.Id) == true && call is not (TestPages.Critical or TestPages.Important)) continue;
                if (call == TestPages.NotNeeded)
                {
                    if (p.Mark is "none" or "runs" or "read") none.Add(new NoTest(p.Place ?? f.File, f.Name, p.Name, p.Mark, "no test written: you said this rule needs none"));
                    continue;
                }
                if (p.Rule)
                {
                    if (p.Place is { } rp && taken.Add(rp)) none.Add(new NoTest(rp, f.Name, p.Name, p.Mark, NoTestWords + " (" + TestPages.RuleWhy + ")"));
                    continue;
                }
                if (p.Mark is not ("none" or "runs" or "read")) continue;
                var way = 0;
                if (!p.Main && !map.IsShared(p)) { ways.TryGetValue((p.Kind, p.Name), out way); ways[(p.Kind, p.Name)] = way + 1; }
                var group = p.Kind == Locked ? Locked : p.Main ? MainGroup : map.IsShared(p) ? SharedGroup : OwnGroup;
                Gap? gap;
                string? why;
                if (p.Main)
                {
                    if (f.IsShared) continue;   // D530: shared code's main path is no behaviour
                    (gap, why) = MainGap(f, p, Json(), byPlace, Text, taken, group);
                    if (gap is null && why is null) continue;
                }
                else
                {
                    if (TestCases.SplitAt(p.Place) is not { } at || !taken.Add(p.Place!)) continue;
                    (gap, why) = ExitGap(f, p, at.File, at.Line, Json(), byPlace, Text, group);
                }
                if (gap is null) { none.Add(new NoTest(p.Place ?? f.File, f.Name, p.Name, p.Mark, NoTestWords + (why is null ? "" : $" ({why})"))); continue; }
                gap = gap with { Words = words?.Invoke(f, p) };
                found.Add((gap, Math.Min(Serious(call), 2), Array.IndexOf(Groups, group), Tier(p.Mark), way, fi));
            }
        }
        var ordered = found.OrderBy(x => x.Call).ThenBy(x => x.Group).ThenBy(x => x.Tier).ThenBy(x => x.Way).ThenBy(x => x.FlowIndex)
            .ThenBy(x => x.Gap.File, O).ThenBy(x => x.Gap.Line).Select(x => x.Gap).ToList();
        var picked = ordered.Take(Math.Max(0, max)).Select((g, i) => g with { Id = $"P{i + 1}" }).ToList();
        return (picked, none, ordered.Count - picked.Count);
    }

    static (Gap?, string?) ExitGap(TestPages.FlowRow f, TestPages.PathRow p, string file, int line, JsonObject json,
        Dictionary<string, List<CheckVerdict>> byPlace, Func<string, string?> text, string group)
    {
        var exit = (json["exits"]?.AsArray() ?? []).OfType<JsonObject>().FirstOrDefault(e => (string?)e["at"] == p.Place);
        if (exit is null) return (null, "its exit isn't in the flow file");
        var kind = (string?)exit["kind"] ?? "";
        var what = (string?)exit["what"] ?? p.Name;
        var c = (exit["conditions"]?.AsArray() ?? []).OfType<JsonObject>().FirstOrDefault();
        var cond = c is not null && TestCases.SplitAt((string?)c["at"]) is { } ca ? new Condition((string?)c["kind"] ?? "none", (string?)c["code"] ?? "", ca.File, ca.Line)
            : new Condition("none", "", file, line);
        if (byPlace.GetValueOrDefault(p.Place!)?.Any(v => v.Verdict == CheckVerdict.DoesntCompile) == true) return (null, "switched off, the code doesn't compile");
        var edited = kind == "throw" ? file : cond.File;
        if (text(edited) is not { } t) return (null, "its file is gone");
        var (switched, why) = SwitchOff.Switched(t, kind, line, cond, what);
        if (switched is null) return (null, why);
        return (new Gap(ExitKind, p.Place!, file, line, f.Id, f.Name, p.Name, what, (string?)exit["code"] ?? p.Code ?? "", cond, kind, edited, p.Mark, group, null, p.Runs), null);
    }

    /// <summary>A main path: its first change step (D522) that no class checks yet and code can skip. (null, null) when its
    /// places are all taken by an earlier area.</summary>
    static (Gap?, string?) MainGap(TestPages.FlowRow f, TestPages.PathRow p, JsonObject json, Dictionary<string, List<CheckVerdict>> byPlace,
        Func<string, string?> text, HashSet<string> taken, string group)
    {
        var steps = (json["steps"]?.AsArray() ?? []).OfType<JsonObject>()
            .Select(s => (Kind: (string?)s["kind"] ?? "", What: (string?)s["what"] ?? "", At: TestCases.SplitAt((string?)s["at"]), Code: (string?)s["code"] ?? ""))
            .Where(s => s.At is { } a && a.File.EndsWith(".cs", StringComparison.Ordinal) && a.Line > 0 && TestedBy.IsChange(s.Kind, s.What))
            .DistinctBy(s => s.At).ToList();
        if (steps.Count == 0) return (null, "a flow that changes nothing: its main path has no change code can skip");
        string? firstWhy = null;
        var open = false;
        foreach (var s in steps)
        {
            var (file, line) = s.At!.Value;
            var place = $"{file}:{line}";
            var verdicts = byPlace.GetValueOrDefault(place) ?? [];
            if (verdicts.Any(v => v.Verdict == CheckVerdict.Checks)) continue;
            if (taken.Contains(place)) continue;
            open = true;
            if (verdicts.Any(v => v.Verdict == CheckVerdict.DoesntCompile)) { firstWhy ??= "skipped, the code doesn't compile"; continue; }
            if (text(file) is not { } t) { firstWhy ??= "its file is gone"; continue; }
            var none = new Condition("none", "", file, line);
            var (switched, why) = SwitchOff.Switched(t, SwitchOff.Change, line, none, s.What);
            if (switched is null) { firstWhy ??= why; continue; }
            taken.Add(place);
            return (new Gap(ChangeKind, place, file, line, f.Id, f.Name, p.Name, s.What, s.Code, none, SwitchOff.Change, file, p.Mark, group, null, p.Runs), null);
        }
        return open ? (null, firstWhy) : (null, null);
    }

    // ---- tests fill: pick and prepare -------------------------------------------------------------------------------------

    /// <summary>D759, D768: one run's worth: a feature's behaviours (an FSD section, or one the FSD has no section for), or what is left of a
    /// part of the app. Each has its own folder, worktree and branch, so two features of one part never stand in each other's way.
    /// <see cref="Row"/> carries its name, its folder name and its behaviours; <see cref="Call"/> its most serious rank.</summary>
    public sealed record Unit(TestPages.AreaRow Row, TestPages.SectionRow? Section, string Call, BehaviourGroups.Group? Feature = null)
    {
        public bool IsArea => Section is null && Feature is null;
        public string Title => Section is not null ? $"FSD section {Row.Name}" : Feature is not null ? $"Feature {Row.Name}" : $"Area {Row.N} · {Row.Name}";
        public string Short => IsArea ? $"Area {Row.N}" : Row.Name;
    }

    static string Slug(string s) =>
        string.Join('-', s.ToLowerInvariant().Split([.. s.ToLowerInvariant().Where(c => !char.IsAsciiLetterOrDigit(c)).Distinct()], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A section's folder and branch name: its document and permanent id, which a new number or title never changes.</summary>
    public static string SlugOf(TestPages.SectionRow s) => Slug($"{s.Doc} {s.Id}");

    /// <summary>A feature's: the end of its id, readable, with a few letters of the whole id's hash, which keep two apart and never change.</summary>
    public static string SlugOf(BehaviourGroups.Group g) => $"{Slug(g.Id[(g.Id.LastIndexOf('|') + 1)..])}-{TestCoverage.Hash(g.Id)[..4]}".TrimStart('-');

    static int Serious(string call) => call switch { TestPages.Critical => 0, TestPages.Important => 1, TestPages.NotNeeded => 2, _ => 3 };

    /// <summary>
    /// D759: the chosen areas' behaviours as runs. A behaviour goes with the section named, else with the section or feature whose rank
    /// it takes (<see cref="TestPages.TestMap.Inherited"/>: one, so never in two runs), else with its area; an area named with
    /// <c>--area</c> stays whole. Critical ones first (D525 (3)), a run counting as its most serious behaviour does (D757).
    /// </summary>
    public static List<Unit> Units(TestPages.TestMap map, IReadOnlyList<TestPages.AreaRow> chosen, IReadOnlyCollection<int> areas, IReadOnlyCollection<TestPages.SectionRow> named)
    {
        var all = chosen.SelectMany(a => a.Flows.Select(f =>
        {
            var rank = named.Count > 0 || areas.Contains(a.N) || f.IsShared ? null : map.Inherited(a, f);
            return (Area: a, Flow: f, Section: named.Count > 0 ? named.FirstOrDefault(s => TestPages.IsIn(f, s)) ?? named.First(s => map.Covers(s, f)) : rank?.Section, Feature: rank?.Feature);
        })).ToList();
        var order = map.Sections.Select((s, i) => (s.Key, i)).ToDictionary(x => x.Key, x => x.i, O);
        string Most(IEnumerable<string> calls) => calls.OrderBy(Serious).First();
        var units = all.Where(x => x.Section is not null).GroupBy(x => x.Section!.Key, O).Select(g =>
            {
                var s = g.First().Section!;
                return new Unit(new TestPages.AreaRow(g.Min(x => x.Area.N), s.Label, SlugOf(s), [.. g.Select(x => x.Flow)]), s, Most(g.SelectMany(x => new[] { map.CallOf(x.Area, x.Flow), TestPages.MarkedRule(map, x.Flow) })));
            })
            .Concat(all.Where(x => x.Section is null && x.Feature is not null).GroupBy(x => x.Feature!.Id, O).Select(g =>
            {
                var f = g.First().Feature!;
                return new Unit(new TestPages.AreaRow(g.Min(x => x.Area.N), f.Label, SlugOf(f), [.. g.Select(x => x.Flow)]), null, Most(g.SelectMany(x => new[] { map.CallOf(x.Area, x.Flow), TestPages.MarkedRule(map, x.Flow) })), f);
            }))
            .Concat(all.Where(x => x.Section is null && x.Feature is null).GroupBy(x => x.Area.N).Select(g =>
            {
                var a = g.First().Area;
                return new Unit(a with { Flows = [.. g.Select(x => x.Flow)] }, null, Most(g.SelectMany(x => new[] { map.CallOf(a, x.Flow), TestPages.MarkedRule(map, x.Flow) }).Append(map.CallOf(a))));
            }));
        return [.. units.OrderBy(u => Math.Min(Serious(u.Call), 2)).ThenBy(u => u.Row.N).ThenBy(u => u.Section is not null ? 0 : u.Feature is not null ? 1 : 2)
            .ThenBy(u => u.Section is null ? 0 : order[u.Section.Key]).ThenBy(u => u.Feature?.Id, O)];
    }

    static bool HasRun(string root, string slug) =>
        Git.Run(root, "rev-parse", "--verify", "--quiet", "refs/heads/" + Branch(slug)).Ok || Directory.Exists(Worktree(root, slug));

    /// <summary>
    /// <c>tests fill --map &lt;id&gt; [--area n]… [--section id]… [--max N] [--max-cost N|none] [--replace]</c>: the chosen areas' and
    /// sections' paths, critical ones first. Without a cost choice they are counted and listed (rule 9). With one, each with a
    /// path gets its branch and worktree (the checkout must be clean, D350's <c>dirty_base</c>) and the writer's input; one call
    /// each. D759: one that has a run already is left alone and listed (<c>held</c>), and the others go on; it is refused when
    /// it was named or nothing else is left. <c>--replace</c> takes away only a run that was named, or the only one there is.
    /// </summary>
    public static (JsonObject Result, RunStep? Step) Run(StangentRepo repo, CodeGraph graph, string? mapId, IReadOnlyCollection<int> areas, int? max, string? maxCost, bool replace, IReadOnlyCollection<string>? sections = null)
    {
        var root = repo.Root;
        double? cap = maxCost switch
        {
            null => null,
            "none" => DefaultUsd,
            var v when double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0 => d,
            _ => throw new StangentException("usage", "--max-cost takes a dollar figure (1.5) or `none`.", ExitCodes.Usage),
        };
        var perArea = max ?? DefaultMax;
        if (perArea < 1) throw new StangentException("usage", "--max takes a number of paths per area, 1 or more.", ExitCodes.Usage);
        var map = TestPages.Load(root);
        TestPages.CheckMapId(map, mapId);
        var named = TestWords.NamedSections(map, areas, sections);
        var chosen = TestWords.Chosen(map, areas, sections: named);
        // D773: a rule marked critical or important gets its test though nothing ranks its behaviour; the rest of that behaviour waits.
        var markedOnly = named.Count > 0 ? [] : map.Areas.SelectMany(a => a.Flows).Where(f => TestPages.MarkedRule(map, f).Length > 0).Select(f => f.Id)
            .Except(chosen.SelectMany(a => a.Flows).Select(f => f.Id), O).ToHashSet(O);
        if (markedOnly.Count > 0)
            chosen = [.. map.Areas.Select(a => a with { Flows = [.. a.Flows.Where(f => markedOnly.Contains(f.Id) || chosen.Any(c => c.N == a.N && c.Flows.Contains(f)))] }).Where(a => a.Flows.Count > 0)];
        if (chosen.Count == 0)
            throw new StangentException("no_areas", "Nothing is ranked critical or important and no area was named: rank features first (`/stangent:tests`), or name some with --section <id> or --area <n>.", ExitCodes.Usage);
        var checks = TestChecks.Load(root);
        var wordsFile = TestWords.Load(root);
        var picksOf = new Dictionary<string, (TestCases.Picks? Picks, TestWords.Worded? Words)>(O);
        string? Words(TestPages.FlowRow f, TestPages.PathRow p)
        {
            if (!picksOf.TryGetValue(f.Id, out var w))
            {
                var picks = TestCases.For(root, f, map.IsShared);
                picksOf[f.Id] = w = (picks, picks is null ? null : TestWords.For(wordsFile, picks));
            }
            if (w.Picks is null || w.Words is null) return null;
            var item = w.Picks.Paths.FirstOrDefault(kv => kv.Value.Contains(p)).Key;
            return item is null ? null : w.Words.Lines.GetValueOrDefault(item);
        }
        var taken = new HashSet<string>(O);
        var byArea = Units(map, chosen, areas, named).Select(u => (Unit: u, Pick: Pick(root, map, u.Row, checks, taken, perArea, Words, markedOnly))).ToList();
        var open = byArea.Where(x => x.Pick.Picked.Count > 0).ToList();
        // D759: a run already there holds tests nobody has merged yet: it is never in the way of another one.
        bool Asked(Unit u) => u.IsArea ? areas.Contains(u.Row.N) : named.Count > 0;
        var anyAsked = areas.Count > 0 || named.Count > 0;
        var there = open.Where(x => HasRun(root, x.Unit.Row.Slug)).Select(x => x.Unit).ToList();
        if (cap is not null && replace && !anyAsked && there.Count > 1)
            throw new StangentException("replace_which", $"--replace would take away {there.Count} runs and the tests on them: {string.Join(", ", there.Select(u => $"{u.Short} ({Branch(u.Row.Slug)})"))}. Say which with --section <id> or --area <n>.", ExitCodes.Usage);
        var held = there.Where(u => !(replace && (Asked(u) || !anyAsked))).ToList();
        var waiting = open.Where(x => !held.Contains(x.Unit)).ToList();
        if (cap is not null && (held.FirstOrDefault(Asked) ?? (waiting.Count == 0 ? held.FirstOrDefault() : null)) is { } first)
            throw new StangentException("fill_exists", $"{first.Short} already has a fill run (branch {Branch(first.Row.Slug)}). Merge or read it first; pass --replace to start again: it removes that worktree and branch.", ExitCodes.Usage);
        var result = new JsonObject
        {
            ["map"] = map.MapId, ["max"] = perArea,
            ["paths"] = waiting.Sum(x => x.Pick.Picked.Count), ["left"] = byArea.Sum(x => x.Pick.Left), ["noTest"] = byArea.Sum(x => x.Pick.NoTest.Count),
            ["held"] = new JsonArray([.. held.Select(u => (JsonNode)new JsonObject { ["name"] = u.Short, ["branch"] = Branch(u.Row.Slug) })]),
            ["byArea"] = new JsonArray([.. byArea.Select(x => (JsonNode)new JsonObject
            {
                ["area"] = x.Unit.IsArea ? x.Unit.Row.N : null, ["section"] = x.Unit.Section?.Key, ["feature"] = x.Unit.Feature?.Id, ["name"] = x.Unit.Row.Name, ["call"] = x.Unit.Call,
                ["branch"] = Branch(x.Unit.Row.Slug), ["held"] = held.Contains(x.Unit),
                ["paths"] = new JsonArray([.. x.Pick.Picked.Select(g => (JsonNode)$"{g.Id} {g.Group} {Mark(g.Mark)} {g.Place} {g.Name}")]),
                ["left"] = x.Pick.Left,
                ["noTest"] = new JsonArray([.. x.Pick.NoTest.Select(n => (JsonNode)new JsonObject { ["place"] = n.Place, ["flow"] = n.FlowName, ["path"] = n.Name, ["why"] = n.Why })]),
            })]),
        };
        var heldNote = held.Count == 0 ? "" : $" Left alone, with a run of {(held.Count == 1 ? "its" : "their")} own to read and merge first: {string.Join(", ", held.Select(u => $"{u.Short} ({Branch(u.Row.Slug)})"))}.";
        if (waiting.Count == 0)
        {
            result["summary"] = held.Count > 0 ? "Nothing new to fill." + heldNote : "Nothing to fill: no ❌ or 🟡 path here is one code can switch off to prove a new test.";
            return (result, null);
        }
        var (inAreas, inSections, inFeatures) = (waiting.Count(x => x.Unit.IsArea), waiting.Count(x => x.Unit.Section is not null), waiting.Count(x => x.Unit.Feature is not null));
        var where = string.Join(" and ", new[] { inSections > 0 ? $"{inSections} FSD section{(inSections == 1 ? "" : "s")}" : "", inFeatures > 0 ? $"{inFeatures} feature{(inFeatures == 1 ? "" : "s")} not in the FSD" : "", inAreas > 0 ? $"{inAreas} area{(inAreas == 1 ? "" : "s")}" : "" }.Where(x => x.Length > 0));
        if (cap is null)
        {
            result["summary"] = $"{result["paths"]} path{((int)result["paths"]! == 1 ? "" : "s")} in {where} wait for the test writer (paid, rule 9); {result["noTest"]} get no test (nothing code can switch off), {result["left"]} wait for a later run (--max {perArea}).{heldNote}";
            result["next"] = $"Choose a cost cap: `plugin/scripts/tests-fill-run.sh --max-cost {DefaultUsd.ToString(CultureInfo.InvariantCulture)} --map {map.MapId}{TestPages.ChoiceArgs(map, areas, named)}` (about $1–3 each).";
            return (result, null);
        }
        var (step, warnings) = Prepare(repo, graph, map.MapId, waiting.Select(x => (x.Unit, x.Pick.Picked)).ToList(), cap.Value);
        if (warnings.Count > 0) result["warnings"] = new JsonArray([.. warnings.Select(w => (JsonNode)w)]);
        result["summary"] = $"{result["paths"]} paths in {where} prepared for the test writer, one call each, each on its own branch.{heldNote}";
        return (result, step);
    }

    static string Mark(string mark) => mark switch { "none" => "❌", "read" => "🟡 read", _ => "🟡" };

    /// <summary>The checkout's tracked changes outside stangent's folder: the base must be a known commit (D350).</summary>
    static List<string> Dirty(string root)
    {
        var prefix = Git.Must(root, "rev-parse", "--show-prefix").Trim();
        return [.. Git.Run(root, "diff", "--name-only", "-z", "HEAD").Out.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => prefix.Length > 0 && p.StartsWith(prefix, StringComparison.Ordinal) ? p[prefix.Length..] : p)
            .Where(p => p != ".stangent" && !p.StartsWith(".stangent/", StringComparison.Ordinal)).Order(O)];
    }

    static (RunStep Step, List<string> Warnings) Prepare(StangentRepo repo, CodeGraph graph, string mapId, List<(Unit Unit, List<Gap> Gaps)> units, double cap)
    {
        var root = repo.Root;
        if (!Git.Run(root, "rev-parse", "--is-inside-work-tree").Ok)
            throw new StangentException("not_git", $"{root} isn't in a git repo: gap tests are written on a branch of their own (D525, D347).", ExitCodes.Usage);
        var dirty = Dirty(root);
        if (dirty.Count > 0)
            throw new StangentException("dirty_base", $"The checkout has changes ({string.Join(", ", dirty.Take(5))}{(dirty.Count > 5 ? ", …" : "")}): commit or put them aside first, so each area's branch starts from a known commit.", ExitCodes.Usage, dirty);
        var baseCommit = Git.Must(root, "rev-parse", "HEAD").Trim();
        var prefix = Git.Must(root, "rev-parse", "--show-prefix").Trim();
        var dir = RunDir(root);
        var warnings = new List<string>();
        if (!Git.Run(root, "check-ignore", "-q", ".stangent/tests-fill/x").Ok)
            warnings.Add("`.stangent/tests-fill/` isn't git-ignored here: add it to .gitignore, or the worktrees show as untracked");
        var facts = new TestRead.Facts(graph, root);
        var coverage = TestCoverage.Load(root);
        var byFile = graph.AllNodes.Where(n => n.File is not null).ToLookup(n => n.File!, O);
        var list = new JsonArray();
        foreach (var (u, gaps) in units)
        {
            var a = u.Row;
            var wt = Worktree(root, a.Slug);
            if (Directory.Exists(wt)) Git.Run(root, "worktree", "remove", "--force", wt);
            Git.Run(root, "worktree", "prune");
            if (Git.Run(root, "rev-parse", "--verify", "--quiet", "refs/heads/" + Branch(a.Slug)).Ok) Git.Must(root, "branch", "-D", Branch(a.Slug));
            Stangent.Core.RunShelf.Clear(AreaDir(root, a.Slug));   // AU.2: an earlier run is kept under .stangent/runs/
            Directory.CreateDirectory(AreaDir(root, a.Slug));
            Git.Must(root, "worktree", "add", "-q", "-b", Branch(a.Slug), wt, baseCommit);
            var wtRoot = prefix.Length == 0 ? wt : Path.Combine(wt, prefix.TrimEnd('/'));
            // As `fix start` does: stangent's settings when the repo doesn't track them, and the graph (D447's check reads it).
            if (!File.Exists(Path.Combine(wtRoot, StangentRepo.ConfigFile))) File.Copy(Path.Combine(root, StangentRepo.ConfigFile), Path.Combine(wtRoot, StangentRepo.ConfigFile));
            Directory.CreateDirectory(Path.Combine(wtRoot, ".stangent"));
            if (File.Exists(GraphStore.PathFor(repo))) File.Copy(GraphStore.PathFor(repo), Path.Combine(wtRoot, ".stangent", "graph.sqlite"), overwrite: true);
            var wtRepo = StangentRepo.Discover(wtRoot);
            var files = gaps.Select(g => g.File).Distinct(O).ToList();
            var projects = files.SelectMany(f => byFile[f]).Select(n => n.Project).OfType<string>()
                .Where(p => p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)).Select(p => p.StartsWith("project:", StringComparison.Ordinal) ? p["project:".Length..] : p).Distinct(O).ToList();
            // D535 (4): unit and integration levels only; a browser test can't be switched off by code.
            var targets = TestTargets.Find(wtRepo, projects, files).Where(t => t.Kind != TestTarget.Playwright).Select(t => (Level: TestTargets.IsIntegration(wtRepo, t.Project) ? AcceptanceTests.Integration : AcceptanceTests.Unit, Target: t)).ToList();
            foreach (var t in TestTargets.Integration(wtRepo)) if (!targets.Any(x => x.Target.Id == t.Id)) targets.Add((AcceptanceTests.Integration, t));
            var nearest = gaps.ToDictionary(g => g.Id, g => Nearest(g, facts, coverage), O);
            File.WriteAllText(Path.Combine(AreaDir(root, a.Slug), InputFile), Input(repo, u, gaps, targets, nearest));
            var area = new JsonObject
            {
                ["n"] = u.IsArea ? a.N : null, ["section"] = u.Section?.Key, ["feature"] = u.Feature?.Id, ["name"] = a.Name, ["slug"] = a.Slug, ["branch"] = Branch(a.Slug), ["worktree"] = Rel(root, wt), ["wtRoot"] = Rel(root, wtRoot),
                ["retryUsed"] = false, ["before"] = ExistingTests.Snapshot(wtRoot),
                ["targets"] = new JsonArray([.. targets.Select(t => (JsonNode)new JsonObject { ["level"] = t.Level, ["spec"] = t.Target.ToJson() })]),
                ["paths"] = new JsonArray([.. gaps.Select(g => (JsonNode)new JsonObject
                {
                    ["id"] = g.Id, ["kind"] = g.Kind, ["place"] = g.Place, ["file"] = g.File, ["line"] = g.Line, ["flow"] = g.Flow, ["name"] = g.Name, ["what"] = g.What,
                    ["condition"] = new JsonObject { ["kind"] = g.Condition.Kind, ["code"] = g.Condition.Code, ["file"] = g.Condition.File, ["line"] = g.Condition.Line },
                    ["switchKind"] = g.SwitchKind, ["switchFile"] = g.SwitchFile, ["mark"] = g.Mark, ["group"] = g.Group,
                })]),
                ["open"] = new JsonArray([.. gaps.Select(g => (JsonNode)g.Id)]),
                ["kept"] = new JsonArray(), ["dropped"] = new JsonArray(), ["gaveUp"] = new JsonArray(),
            };
            if (targets.Count == 0)
            {
                area["note"] = "no unit or integration test project covers this code: nothing to write in";
                MoveStage(root, area, "prepared", "no test target");
                MoveStage(root, area, "failed", "no test target");
            }
            else MoveStage(root, area, "prepared", $"{gaps.Count} paths to write");
            list.Add(area);
        }
        var state = new JsonObject
        {
            ["map"] = mapId, ["commit"] = baseCommit, ["capUsd"] = cap, ["areas"] = list, ["usage"] = Usage.None.ToJson(),
            ["kept"] = 0, ["dropped"] = 0, ["gaveUp"] = 0,
        };
        Save(root, state);
        var first = list.OfType<JsonObject>().FirstOrDefault(x => (string?)x["stage"] == "prepared");
        return (first is null ? new RunStep("failed", "none", Errors: ["no area has a test project to write in"]) : Next(root, first, "prepared"), warnings);
    }

    /// <summary>D480: the test classes to follow: those that run the path today, else those coverage saw run its method; at
    /// most three, each with its files.</summary>
    static List<(string Class, IReadOnlyList<string> Files)> Nearest(Gap g, TestRead.Facts facts, TestCoverage? coverage)
    {
        var classes = g.Runs.ToList();
        if (classes.Count == 0 && coverage is not null && facts.MethodAt(g.File, g.Line) is { } m)
            classes = [.. Enumerable.Range(m.Line, Math.Max(m.EndLine, m.Line) - m.Line + 1).SelectMany(l => coverage.ClassesAt(g.File, l)).Distinct(O).Order(O)];
        return [.. classes.Take(3).Select(c => (c, facts.TestFilesOf(c)))];
    }

    /// <summary>D535 (5): the repo's own way of starting what its tests need, found by code (D490 (1)): compose files, an Aspire
    /// AppHost, a test file starting a container. Listed for the writer; <c>tests.services</c> in stangent.yaml, once a
    /// developer confirms it (D73), is what the writer is told to use.</summary>
    public static List<string> ServiceSetup(string root)
    {
        var found = new List<string>();
        foreach (var f in Directory.EnumerateFiles(root, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true }))
        {
            var rel = Rel(root, f);
            if (rel.StartsWith(".", StringComparison.Ordinal) || rel.Contains("/node_modules/", StringComparison.Ordinal) || rel.Contains("/bin/", StringComparison.Ordinal) || rel.Contains("/obj/", StringComparison.Ordinal)) continue;
            var name = Path.GetFileName(f);
            if (name.StartsWith("docker-compose", StringComparison.OrdinalIgnoreCase) || name.StartsWith("compose.", StringComparison.OrdinalIgnoreCase)) found.Add(rel);
            else if (name.EndsWith(".AppHost.csproj", StringComparison.OrdinalIgnoreCase)) found.Add(rel);
        }
        return [.. found.Order(O).Take(10)];
    }

    static string Input(StangentRepo repo, Unit u, List<Gap> gaps, List<(string Level, TestTarget Target)> targets, Dictionary<string, List<(string Class, IReadOnlyList<string> Files)>> nearest)
    {
        static string C(string s) => "`" + s.Replace("`", "'", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal) + "`";
        var sb = new StringBuilder("# Instructions\n\n").Append(AiStep.Instructions(Instructions)).Append($"\n# {u.Title}\n\n");
        sb.Append("## Test targets (write only in these, run only these commands)\n\n");
        foreach (var (level, t) in targets)
        {
            sb.Append($"- **{t.Id}** ({level}): files in {C(t.Dir + "/")} matching {string.Join(", ", t.Patterns.Select(C))}");
            if (t.BuildCommand is { } b) sb.Append($"; build {C(b)}");
            if (t.Runner == "dotnet") sb.Append($"; run {C($"dotnet test '{t.Project}'")} (add `--filter \"FullyQualifiedName~<your test>\"`)");
            sb.Append('\n');
        }
        var services = repo.Config.Tests.Services;
        var setup = ServiceSetup(repo.Root);
        sb.Append("\n## Services\n\n").Append(services is { Length: > 0 } s ? $"Start what the tests need as the repo does: {C(s)} (confirmed in stangent.yaml `tests.services`).\n"
            : setup.Count > 0 ? $"None confirmed in stangent.yaml `tests.services`; the repo has {string.Join(", ", setup.Select(C))}. Use the in-memory or SQLite setup the nearby tests use.\n"
            : "None: the tests here start nothing outside the test process; use the in-memory or SQLite setup the nearby tests use.\n");
        var skills = Directory.Exists(Path.Combine(repo.Root, ".claude", "skills"))
            ? Directory.EnumerateFiles(Path.Combine(repo.Root, ".claude", "skills"), "SKILL.md", SearchOption.AllDirectories).Select(f => Rel(repo.Root, f)).Order(O).Take(12).ToList() : [];
        if (skills.Count > 0) sb.Append("\n## The repo's committed skills (D430)\n\nRead those about tests before writing: ").Append(string.Join(", ", skills.Select(C))).Append('\n');
        sb.Append("\n## Paths\n\n");
        foreach (var g in gaps)
        {
            var kind = g.Kind == ExitKind ? "an early exit" : "a change the main path makes";
            sb.Append($"### {g.Id} · {(g.Group == Locked ? "🔒 " : "")}{kind} · {C(g.Place)} · flow \"{g.FlowName}\"\n\n");
            if (g.Words is { Length: > 0 } w) sb.Append($"- In the PM's words: {w}\n");
            // G.2 (D688): what the app's code says here, fenced as data.
            sb.Append(Untrusted.Wrap($"the app's code, {g.Place}", $"- What happens: {g.What}\n- The line: {C(g.Code)}\n"
                + (g.Condition.Kind != "none" ? $"- Its condition: {g.Condition.Kind} {C(g.Condition.Code)} at {C($"{g.Condition.File}:{g.Condition.Line}")}\n" : "")));
            sb.Append("- Code switches it off by: ").Append(g.Kind == ChangeKind ? "skipping that statement, so the change never happens"
                : g.What.StartsWith("throws ", StringComparison.Ordinal) ? "throwing another error type instead of this one" : "making its condition never true, so the code runs on past it").Append('\n');
            sb.Append($"- Today: {(g.Mark == "none" ? "❌ no test runs it" : "🟡 tests run it, none is seen failing when it's switched off")}\n");
            var near = nearest.GetValueOrDefault(g.Id) ?? [];
            if (near.Count > 0) sb.Append("- Tests that run it today (follow their setup): ").Append(string.Join("; ", near.Select(n => $"{C(n.Class)} in {string.Join(", ", n.Files.Take(2).Select(C))}"))).Append('\n');
            sb.Append('\n');
        }
        sb.Append("# Output schema\n\n```json\n").Append(SchemaRegistry.EmbeddedText(OutputSchema).TrimEnd('\n')).Append("\n```\n");
        return sb.ToString();
    }

    static RunStep Next(string root, JsonObject area, string status)
    {
        var slug = (string)area["slug"]!;
        return new RunStep(status, "write", Writer,
            $"Input: {Rel(root, Path.Combine(AreaDir(root, slug), InputFile))}\nWrite your JSON to: {Rel(root, Path.Combine(AreaDir(root, slug), OutputFile))}",
            Rel(root, Path.Combine(AreaDir(root, slug), OutputFile)), Schema: OutputSchema);
    }

    static void MoveStage(string root, JsonObject area, string to, string reason) =>
        StateChanges.Apply(root, area, StateKinds.TestsFillRun, $"tests-fill/{(string)area["slug"]!}", to, StateActor.Code("stangent tests fill"), reason);

    static void Save(string root, JsonObject state)
    {
        Directory.CreateDirectory(RunDir(root));
        Quotes.WriteAtomic(Path.Combine(RunDir(root), "state.json"), CanonicalJson.Serialize(state));
    }

    static JsonObject? Load(string root) => PageRun.LoadJson(Path.Combine(RunDir(root), "state.json")) as JsonObject;

    static JsonObject? Current(JsonObject state) => (state["areas"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(a => (string?)a["stage"] is "prepared" or "retry");

    /// <summary>What is left of the cap, rounded down to the cent: never more than is left (the guards' rounding up let a call
    /// spend past the cap).</summary>
    public static double Left(double cap, double spent) => Math.Max(0.01, Math.Floor((cap - spent) * 100) / 100);

    /// <summary>D60: the writer's limits for the current area: it works in the area's worktree (<c>cwd</c>), reads only there,
    /// edits only the targets' test folders, runs only their build and test commands; its turns and what is left of the cap.
    /// Paths absolute (D89).</summary>
    public static JsonObject DriverLimits(StangentRepo repo)
    {
        var state = Load(repo.Root) ?? throw new StangentException("not_prepared", "No fill run: run `stangent tests fill --map <id> --max-cost <usd>` first.", ExitCodes.Usage);
        var area = Current(state) ?? throw new StangentException("not_prepared", "The fill run has no area left to write.", ExitCodes.Usage);
        var wtRoot = Path.GetFullPath(Path.Combine(repo.Root, (string)area["wtRoot"]!));
        var tools = new List<string> { $"Read({ClaudeRules.Absolute(wtRoot)}/**)" };
        foreach (var t in (area["targets"] as JsonArray ?? []).Select(t => TestTarget.FromJson(t!["spec"]!)))
        {
            tools.AddRange(t.EditRules(wtRoot));
            if (t.BuildCommand is { } b) tools.Add($"Bash({b}:*)");
            if (t.Runner == "dotnet") { tools.Add($"Bash(dotnet test '{t.Project}':*)"); tools.Add($"Bash(dotnet test --project '{t.Project}':*)"); }
        }
        var cap = (double?)state["capUsd"] ?? DefaultUsd;
        return new JsonObject
        {
            ["cwd"] = wtRoot, ["tools"] = "Read,Glob,Grep,Edit,Write,Bash",
            ["allowedTools"] = new JsonArray([.. tools.Distinct(O).Select(x => (JsonNode)x)]),
            ["disallowedTools"] = new JsonArray($"Edit({ClaudeRules.Absolute(wtRoot)}/.stangent/**)", $"Edit({ClaudeRules.Absolute(wtRoot)}/{StangentRepo.ConfigFile})"),
            ["permissionMode"] = "dontAsk", ["maxTurns"] = MaxTurns, ["env"] = AgentEnv.Limits(repo),
            ["sandbox"] = AgentSandbox.Limits(AgentSandbox.WorktreeDenies(wtRoot), (area["targets"] as JsonArray ?? []).Select(t => TestTarget.FromJson(t!["spec"]!).Runner)),
            ["restore"] = TestTarget.RestoreAll((area["targets"] as JsonArray ?? []).Select(t => TestTarget.FromJson(t!["spec"]!)), wtRoot),
            ["maxBudgetUsd"] = Left(cap, Usage.FromJson(state["usage"]).CostUsd),
        };
    }

    // ---- tests fill-check -------------------------------------------------------------------------------------------------

    /// <summary>One test the writer handed in, as code reads it.</summary>
    public sealed record Written(string Path, string Target, string File, string Name, string Class, string Why);

    /// <summary>"Ns.Class.Method(1)" → "Ns.Class"; null when the name has no class.</summary>
    public static string? ClassOf(string testName)
    {
        var bare = testName.IndexOf('(') is var i and >= 0 ? testName[..i] : testName;
        var dot = bare.LastIndexOf('.');
        return dot > 0 && bare[..dot].Length > 0 ? bare[..dot] : null;
    }

    /// <summary>
    /// D525 (4): the checks that need no run, per test: a path listed and still open, one test per path; a target in the
    /// input whose folder and pattern take the file; the file there; a full name whose class the file declares; no mock in an
    /// integration target's file (D426 (2)). Returns each test's problem (null when none) and the problems of no one test.
    /// </summary>
    public static (Dictionary<Written, string?> PerTest, List<string> Other) Static(string wtRoot, IReadOnlyCollection<string> open,
        IReadOnlyList<(string Level, TestTarget Target)> targets, IReadOnlyList<Written> tests)
    {
        var per = new Dictionary<Written, string?>();
        var other = new List<string>();
        foreach (var dup in tests.GroupBy(t => t.Path).Where(g => g.Count() > 1))
            other.Add($"{dup.Key}: {dup.Count()} tests; write one test per path (data rows allowed)");
        var dups = tests.GroupBy(t => t.Path).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(O);
        foreach (var t in tests)
        {
            string? Problem()
            {
                if (!open.Contains(t.Path)) return $"there's no open path {t.Path} in this area";
                if (dups.Contains(t.Path)) return "one test per path";
                var target = targets.FirstOrDefault(x => x.Target.Id == t.Target);
                if (target.Target is null) return $"no target `{t.Target}` in the input";
                if (!target.Target.Allows(t.File)) return $"`{t.File}` isn't a file `{t.Target}` runs (its folder `{target.Target.Dir}/`, {string.Join(", ", target.Target.Patterns)})";
                var full = System.IO.Path.Combine(wtRoot, t.File);
                if (!File.Exists(full)) return $"`{t.File}` doesn't exist";
                var text = File.ReadAllText(full);
                var cls = t.Class[(t.Class.LastIndexOf('.') + 1)..];
                if (!System.Text.RegularExpressions.Regex.IsMatch(text, $@"\b(class|record)\s+{System.Text.RegularExpressions.Regex.Escape(cls)}\b"))
                    return $"`testName` must be the full name (Ns.Class.Method), and `{t.File}` declares no class `{cls}`";
                if (target.Level == AcceptanceTests.Integration && AcceptanceTests.Mocks(text) is { Count: > 0 } mocks)
                    return $"an integration test runs against the real thing, but `{t.File}` mocks or fakes: {string.Join("; ", mocks.Take(3))} (D426 (2)); make it a unit test";
                return null;
            }
            per[t] = Problem();
        }
        return (per, other);
    }

    /// <summary>D525 (4): a test's runs on today's code: every one passed, or the problem.</summary>
    public static string? PassesToday(IReadOnlyList<JsonObject> runs)
    {
        if (runs.FirstOrDefault(r => (string?)r["result"] == "compile-error") is { } ce) return $"it doesn't compile on today's code (a test that doesn't build fails every test of its project): {(string?)ce["message"]}";
        if (runs.FirstOrDefault(r => (string?)r["result"] == "timeout") is { } to) return $"its run timed out: {(string?)to["message"]}";
        if (runs.Count < RunsToday) return $"it ran {runs.Count} time(s), not {RunsToday}";
        if (runs.FirstOrDefault(r => (string?)r["result"] != "passed") is { } bad)
            return $"it must pass on today's code, every run; run {runs.ToList().IndexOf(bad) + 1} was {(string?)bad["result"]}: {(string?)bad["message"]}";
        return null;
    }

    /// <summary>D525 (4), D535 (2): the new test's run with its path switched off: it must fail, on an assertion or an error,
    /// as layer 2 counts a class failing (D497). A switched build that doesn't compile, or a run that judged nothing, proves
    /// nothing.</summary>
    public static string? FailsSwitchedOff(IReadOnlyList<JsonObject> runs)
    {
        var r = runs.FirstOrDefault();
        return (string?)r?["result"] switch
        {
            "failed-on-assertion" or "failed-other" => null,
            "passed" => "it still passes with the path switched off, so it doesn't check what the path does: assert the refusal, the error's type, the saved row or the sent message",
            "compile-error" => "with the path switched off the test project doesn't compile, so the test can't be seen failing",
            null => "it didn't run with the path switched off",
            var other => $"with the path switched off it didn't fail on a test ({other}): {(string?)r!["message"]}",
        };
    }

    /// <summary>
    /// <c>tests fill-check</c>: the current area's answer checked by code in the area's worktree (<see cref="Static"/>, D447's
    /// <see cref="ExistingTests"/>, <see cref="PassesToday"/>, <see cref="FailsSwitchedOff"/>). Kept tests stay; one retry for the
    /// rest; after it, a failing test is dropped with its file (and any kept test sharing that file), the kept ones committed on
    /// the area's branch with their <c>checks</c> verdicts in its <c>checked.json</c>, and the next area follows.
    /// </summary>
    public static async Task<(JsonObject Result, RunStep Step)> CheckAsync(StangentRepo repo, Usage? usage, IFillRunner runner, CancellationToken ct = default)
    {
        var root = repo.Root;
        var state = Load(root) ?? throw new StangentException("not_prepared", "No fill run: run `stangent tests fill --map <id> --max-cost <usd>` first.", ExitCodes.Usage);
        var area = Current(state);
        if (area is null) return (Report(state, [], "checked"), new RunStep("current", "none"));
        var slug = (string)area["slug"]!;
        var outPath = Path.Combine(AreaDir(root, slug), OutputFile);
        if ((string?)area["stage"] == "retry" && usage is null && !File.Exists(outPath))
            throw new StangentException("no_output", $"The retry has no answer yet ({Rel(root, outPath)}). Run the writer with the retry's prompt, or pass --usage for a call that returned nothing.", ExitCodes.Usage);
        state["usage"] = Usage.FromJson(state["usage"]).Add(usage ?? Usage.None).ToJson();

        var errors = new List<string>();
        var output = PageChecks.Parse(File.Exists(outPath) ? File.ReadAllText(outPath) : "", errors) as JsonObject;
        if (errors.Count == 0 && output is null) errors.Add("The output isn't a JSON object.");
        if (errors.Count == 0) errors.AddRange(SchemaRegistry.Embedded.ValidateDeep(OutputSchema, output!.ToJsonString()).Select(e => $"Schema: {e}"));
        if (output is null && (!File.Exists(outPath) || new FileInfo(outPath).Length == 0))
            errors.Insert(0, "You returned no answer (most likely you ran out of turns or budget). This time, hand in a test for every open path.");

        var wtRoot = Path.GetFullPath(Path.Combine(root, (string)area["wtRoot"]!));
        var wtRepo = StangentRepo.Discover(wtRoot);
        var targets = (area["targets"] as JsonArray ?? []).OfType<JsonObject>().Select(t => ((string)t["level"]!, TestTarget.FromJson(t["spec"]!))).ToList();
        var paths = (area["paths"] as JsonArray ?? []).OfType<JsonObject>().ToDictionary(p => (string)p["id"]!, O);
        var open = (area["open"] as JsonArray ?? []).Select(x => (string)x!).ToList();
        var tests = errors.Count > 0 ? [] : output!["tests"]!.AsArray().OfType<JsonObject>()
            .Select(t => new Written((string)t["path"]!, (string)t["target"]!, TestTarget.Normalize((string)t["testFile"]!), (string)t["testName"]!, ClassOf((string)t["testName"]!) ?? "", ((string)t["why"]!).Trim())).ToList();
        var gaveUp = errors.Count > 0 ? [] : (output!["gaveUp"] as JsonArray ?? []).OfType<JsonObject>().Where(g => open.Contains((string)g["path"]!) && tests.All(t => t.Path != (string)g["path"]!))
            .Select(g => ((string)g["path"]!, ((string)g["why"]!).Trim())).DistinctBy(g => g.Item1).ToList();

        var problems = new Dictionary<string, string>(O);   // by path id
        var (per, other) = Static(wtRoot, open, targets, tests);
        errors.AddRange(other);
        foreach (var t in tests.Where(t => t.Class.Length == 0)) per[t] = "`testName` must be the full name: namespace, class and method (Ns.Class.Method)";
        // D447 (a): its own new tests only; every kept test's file counts as its own too.
        var kept = (area["kept"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var own = tests.Select(t => t.File).Concat(kept.Select(k => (string)k["testFile"]!)).Distinct(O).ToList();
        if (errors.Count == 0)
            foreach (var e in ExistingTests.Problems(wtRepo, area["before"] as JsonObject, own))
            {
                var hit = tests.Where(t => e.Contains($"`{t.File}`", StringComparison.Ordinal)).ToList();
                if (hit.Count == 0) errors.Add(e);
                foreach (var t in hit) per[t] ??= e;
            }
        var good = errors.Count > 0 ? [] : tests.Where(t => per.GetValueOrDefault(t) is null).ToList();
        foreach (var t in tests.Where(t => per.GetValueOrDefault(t) is { } p && paths.ContainsKey(t.Path))) problems[t.Path] = $"`{t.Name}`: {per[t]}";

        var runsDir = Path.Combine(AreaDir(root, slug), "runs", (bool?)area["retryUsed"] == true ? "retry" : "first");
        var proven = new List<Written>();
        foreach (var group in good.GroupBy(t => t.Target))
        {
            var target = targets.First(x => x.Item2.Id == group.Key).Item2;
            var list = group.ToList();
            var today = await runner.RunAsync(wtRepo, Path.Combine(runsDir, "today"), target, [.. list.Select(t => (t.File, t.Name))], RunsToday, ct);
            for (var i = 0; i < list.Count; i++)
            {
                if (PassesToday(i < today.Count ? today[i] : []) is { } why) { problems[list[i].Path] = $"`{list[i].Name}`: {why}"; continue; }
                var p = paths[list[i].Path];
                var switchFile = Path.Combine(wtRoot, (string)p["switchFile"]!);
                var originalBytes = File.ReadAllBytes(switchFile);
                var original = File.ReadAllText(switchFile);
                var c = p["condition"]!;
                var kind = (string)p["switchKind"]!;
                var (switched, cant) = SwitchOff.Switched(original, kind, (int)p["line"]!, new Condition((string)c["kind"]!, (string)c["code"]!, (string)c["file"]!, (int)c["line"]!), (string)p["what"]!);
                if (switched is null) { problems[list[i].Path] = $"code can no longer switch {p["place"]} off ({cant}): was the app's code changed? Change only test files"; continue; }
                List<List<JsonObject>> off;
                try
                {
                    File.WriteAllText(switchFile, switched);
                    off = await runner.RunAsync(wtRepo, Path.Combine(runsDir, "off-" + list[i].Path), target, [(list[i].File, list[i].Name)], 1, ct);
                }
                finally { File.WriteAllBytes(switchFile, originalBytes); }   // byte for byte: a BOM kept, so git sees no change
                if (FailsSwitchedOff(off.FirstOrDefault() ?? []) is { } notProven) { problems[list[i].Path] = $"`{list[i].Name}`: {notProven}"; continue; }
                proven.Add(list[i]);
            }
        }
        foreach (var t in proven)
        {
            var p = paths[t.Path];
            kept.Add(new JsonObject
            {
                ["path"] = t.Path, ["place"] = (string)p["place"]!, ["file"] = (string)p["file"]!, ["line"] = (int)p["line"]!, ["name"] = (string)p["name"]!,
                ["target"] = t.Target, ["testFile"] = t.File, ["testName"] = t.Name, ["class"] = t.Class, ["why"] = t.Why,
                ["hash"] = TestCoverage.Hash(File.ReadAllText(Path.Combine(wtRoot, t.File))),
            });
        }
        area["kept"] = new JsonArray([.. kept.Select(k => k.DeepClone())]);
        var gaveUpList = (area["gaveUp"] as JsonArray ?? []).OfType<JsonObject>().Select(g => g.DeepClone()).ToList();
        foreach (var (id, why) in gaveUp) gaveUpList.Add(new JsonObject { ["path"] = id, ["place"] = (string)paths[id]["place"]!, ["why"] = why });
        area["gaveUp"] = new JsonArray([.. gaveUpList]);
        var stillOpen = open.Where(id => proven.All(t => t.Path != id) && gaveUp.All(g => g.Item1 != id)).ToList();
        foreach (var id in stillOpen.Where(id => !problems.ContainsKey(id) && tests.All(t => t.Path != id))) problems[id] = errors.Count > 0 ? "not checked: the answer as a whole was refused" : "no test was handed in for it, and no `gaveUp`";
        var shown = errors.Concat(problems.OrderBy(kv => kv.Key, O).Select(kv => $"{kv.Key}: {kv.Value}")).ToList();
        area["open"] = new JsonArray([.. stillOpen.Select(id => (JsonNode)id)]);
        // Every file a path's test was written in, on any attempt: a path dropped later takes them all with it.
        var filesOf = area["files"] as JsonObject ?? [];
        foreach (var t in tests.Where(t => paths.ContainsKey(t.Path)))
        {
            var list = filesOf[t.Path] as JsonArray ?? [];
            if (!list.Any(x => (string?)x == t.File)) list.Add(t.File);
            filesOf[t.Path] = list.DeepClone();
        }
        area["files"] = filesOf.DeepClone();

        if (stillOpen.Count > 0 && (bool?)area["retryUsed"] != true)
        {
            area["retryUsed"] = true;
            MoveStage(root, area, "retry", "the code check failed");
            Save(root, state);
            var adir = AreaDir(root, slug);
            var sb = new StringBuilder("# The code check failed\n\nThese paths have no kept test yet. Fix your tests for them (or write new ones), and hand in only these; the kept ones stay as they are. After one more check, a test that still fails is removed with its file:\n\n");
            foreach (var e in shown.Take(80)) sb.Append($"- {e}\n");
            File.WriteAllText(Path.Combine(adir, "feedback.md"), sb.ToString());
            var previous = Path.Combine(adir, "previous-" + OutputFile);
            if (File.Exists(outPath)) File.Move(outPath, previous, overwrite: true); else File.WriteAllText(previous, "(no output)");
            var next = Next(root, area, "retry");
            return (Report(state, shown, "retry"), next with { Errors = shown, Prompt = next.Prompt + $"\nYour previous attempt: {Rel(root, previous)}\nWhat to fix: {Rel(root, Path.Combine(adir, "feedback.md"))}" });
        }

        Finish(root, wtRoot, area, stillOpen, problems, tests);
        state["kept"] = (int)state["kept"]! + (area["kept"] as JsonArray)!.Count;
        state["dropped"] = (int)state["dropped"]! + (area["dropped"] as JsonArray)!.Count;
        state["gaveUp"] = (int)state["gaveUp"]! + (area["gaveUp"] as JsonArray)!.Count;
        MoveStage(root, area, "checked", $"{(area["kept"] as JsonArray)!.Count} kept, {(area["dropped"] as JsonArray)!.Count} dropped");
        Save(root, state);
        WriteReport(root, area);
        if (Current(state) is { } following)
            return (Report(state, shown, "next"), Next(root, following, "prepared") with { Errors = shown.Count > 0 ? shown : null });
        return (Report(state, shown, "checked"), new RunStep("checked", "none", Errors: shown.Count > 0 ? shown : null));
    }

    /// <summary>
    /// The area's end: each still-open path's test is dropped with its file (an existing file put back as the branch has it, a
    /// new one removed), and a kept test sharing such a file with it is dropped too; the kept tests committed on the branch
    /// with their <c>checks</c> verdicts in its <c>checked.json</c> (D525 (4), D535 (1)).
    /// </summary>
    static void Finish(string root, string wtRoot, JsonObject area, List<string> stillOpen, Dictionary<string, string> problems, List<Written> tests)
    {
        var kept = (area["kept"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var dropped = (area["dropped"] as JsonArray ?? []).OfType<JsonObject>().Select(d => d.DeepClone()).ToList();
        // D535 (9), fresh check: every file a dropped or given-up path's test was written in, on either attempt, unless it is
        // a kept test's own file written for that path alone.
        var keptPaths = kept.Select(k => (string)k["path"]!).ToHashSet(O);
        var filesOf = area["files"] as JsonObject ?? [];
        var badFiles = filesOf.Where(kv => !keptPaths.Contains(kv.Key)).SelectMany(kv => (kv.Value as JsonArray ?? []).Select(x => (string)x!)).ToHashSet(O);
        // A kept test whose file changed after it was proven (the retry edited it) is no longer proven.
        foreach (var k in kept.Where(k => (string?)k["hash"] is { } h && (!File.Exists(Path.Combine(wtRoot, (string)k["testFile"]!)) || TestCoverage.Hash(File.ReadAllText(Path.Combine(wtRoot, (string)k["testFile"]!))) != h)).ToList())
        {
            dropped.Add(new JsonObject { ["path"] = (string)k["path"]!, ["why"] = $"kept, but its file `{k["testFile"]}` changed after it was seen failing switched off" });
            kept.Remove(k);
            badFiles.Add((string)k["testFile"]!);
        }
        foreach (var id in stillOpen)
            dropped.Add(new JsonObject { ["path"] = id, ["why"] = problems.GetValueOrDefault(id) ?? "failed twice" });
        foreach (var k in kept.Where(k => badFiles.Contains((string)k["testFile"]!)).ToList())
        {
            dropped.Add(new JsonObject { ["path"] = (string)k["path"]!, ["why"] = $"kept, but its file `{k["testFile"]}` also held a test that failed twice, and is removed with it" });
            kept.Remove(k);
        }
        foreach (var f in badFiles)
        {
            if (Git.Run(wtRoot, "cat-file", "-e", $"HEAD:./{f}").Ok) Git.Run(wtRoot, "checkout", "HEAD", "--", f);
            else if (File.Exists(Path.Combine(wtRoot, f))) File.Delete(Path.Combine(wtRoot, f));
        }
        area["kept"] = new JsonArray([.. kept.Select(k => k.DeepClone())]);
        area["dropped"] = new JsonArray([.. dropped]);
        if (kept.Count == 0) return;
        var checks = TestChecks.Load(wtRoot) ?? new TestChecks();
        string H(string f) => File.Exists(Path.Combine(wtRoot, f)) ? TestCoverage.Hash(File.ReadAllText(Path.Combine(wtRoot, f))) : "";
        foreach (var k in kept)
        {
            var (file, line, cls) = ((string)k["file"]!, (int)k["line"]!, (string)k["class"]!);
            checks.Items.RemoveAll(v => v.File == file && v.Line == line && v.Class == cls);
            var place = H(file);
            checks.Items.Add(new CheckVerdict(file, line, cls, CheckVerdict.Checks, null, false, place, TestChecks.Fingerprint(place, [(string)k["testFile"]!], H)));
        }
        checks.Save(wtRoot);
        var prefix = Git.Must(wtRoot, "rev-parse", "--show-prefix").Trim();
        // New helper or fixture files the writer added in a target's folder go with the tests (the branch must build); never a
        // dropped path's file.
        var targetsHere = (area["targets"] as JsonArray ?? []).Select(t => TestTarget.FromJson(t!["spec"]!)).ToList();
        var helpers = Git.Run(wtRoot, "ls-files", "--others", "--exclude-standard").Out.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(f => !badFiles.Contains(f) && targetsHere.Any(t => t.Allows(f))).ToList();
        Git.Must(wtRoot, ["add", "-f", "--", .. kept.Select(k => prefix + (string)k["testFile"]!).Concat(helpers.Select(h => prefix + h)).Distinct(O), prefix + TestChecks.RelativePath]);
        var lines = string.Join("\n", kept.Select(k => $"- {k["place"]} {k["name"]}: {k["testName"]}"));
        area["commit"] = Git.Commit(wtRoot, $"test: fill {area["name"]} ({kept.Count} path{(kept.Count == 1 ? "" : "s")})\n\nGap tests by stangent tests fill (D525): each passes today and fails with its path switched off.\n\n{lines}");
    }

    /// <summary>The developer's page for the area (<c>/stangent:tests</c> reads it, D525 (5)): each kept test with its path and
    /// "passes today, fails when … is switched off", each dropped or given up with why.</summary>
    static void WriteReport(string root, JsonObject area)
    {
        var sb = new StringBuilder($"# Gap tests: {area["name"]}\n\nBranch `{area["branch"]}` (worktree `{area["worktree"]}`), nothing pushed. Read each test, then merge the branch in your own pull request.\n\n");
        var paths = (area["paths"] as JsonArray ?? []).OfType<JsonObject>().ToDictionary(p => (string)p["id"]!, O);
        sb.Append("## Kept\n\n");
        var kept = (area["kept"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        if (kept.Count == 0) sb.Append("None.\n");
        foreach (var k in kept)
        {
            var p = paths[(string)k["path"]!];
            var how = (string)p["kind"]! == ChangeKind ? $"line {p["line"]}'s change is skipped" : $"line {p["line"]}'s {(((string)p["what"]!).StartsWith("throws ", StringComparison.Ordinal) ? "error" : "check")} is switched off";
            sb.Append($"- **{k["path"]}** {k["name"]} (`{k["place"]}`): `{k["testName"]}` in `{k["testFile"]}`. Passes today, fails when {how}. {k["why"]}\n");
        }
        foreach (var (title, key) in new[] { ("Dropped (failed code's checks twice)", "dropped"), ("Given up by the writer", "gaveUp") })
        {
            var list = (area[key] as JsonArray ?? []).OfType<JsonObject>().ToList();
            if (list.Count == 0) continue;
            sb.Append($"\n## {title}\n\n");
            foreach (var d in list) sb.Append($"- **{d["path"]}** {(paths.TryGetValue((string)d["path"]!, out var p) ? $"{p["name"]} (`{p["place"]}`)" : "")}: {d["why"]}\n");
        }
        // D686: what the writer's commands could see, from the record the driver wrote beside the area.
        if (AgentEnv.ReportSection(Path.Combine(AreaDir(root, (string)area["slug"]!), AgentEnv.RecordFile)) is { } env) sb.Append('\n').Append(env);
        File.WriteAllText(Path.Combine(AreaDir(root, (string)area["slug"]!), "report.md"), sb.ToString());
    }

    static JsonObject Report(JsonObject state, List<string> problems, string stage)
    {
        var areas = (state["areas"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var done = areas.Count(a => (string?)a["stage"] is "checked" or "failed");
        int Sum(string key) => (int?)state[key] ?? 0;
        return new JsonObject
        {
            ["run"] = stage, ["areasDone"] = done, ["areas"] = areas.Count, ["kept"] = Sum("kept"), ["dropped"] = Sum("dropped"), ["gaveUp"] = Sum("gaveUp"),
            ["branches"] = new JsonArray([.. areas.Where(a => a["commit"] is not null).Select(a => (JsonNode)$"{a["branch"]} {((string)a["commit"]!)[..7]}")]),
            ["problems"] = new JsonArray([.. problems.Select(p => (JsonNode)p)]),
            ["summary"] = $"{done} of {areas.Count} area{(areas.Count == 1 ? "" : "s")} done: {Sum("kept")} gap tests kept (pass today, fail switched off), {Sum("dropped")} dropped, {Sum("gaveUp")} given up"
                + (stage == "retry" ? "; the rest back to the writer once" : stage == "next" ? "; the next area next" : ""),
            ["next"] = "Read each area's .stangent/tests-fill/<area>/report.md in `/stangent:tests`, then merge its branch in your own pull request (nothing is pushed, D347).",
        };
    }
}
