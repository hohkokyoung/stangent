using System.Globalization;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Spec.Fsd;

namespace Stangent.Spec.Tests;

/// <summary>
/// D708: what the dashboard's Tests page shows, from the same map <c>tests map</c> writes its pages from, so the page decides
/// nothing (D18): each area and behaviour with one coverage word, the PM's priorities and edge-case answers with their numbers
/// (as <c>tests answer</c> takes them), and which answers differ from the last commit ("Not saved").
/// </summary>
public static partial class TestPages
{
    /// <summary>D708 (1): the coverage words, as the page's API sends them.</summary>
    public const string CoverageNone = "none", CoverageVeryLow = "very-low", CoverageLow = "low", CoverageMedium = "medium",
        CoverageHigh = "high", CoverageNotMeasured = "not-measured";

    /// <summary>
    /// D708 (1): one word for how likely a test notices a break, from paths as counted (a shared check once). Paths not
    /// measured are left out; a path read as checked (D534) counts as checked. None: no test runs any; very low: tests run
    /// some, check none; low: under half checked; medium: half or more; high: 90% or more; not measured: nothing measured.
    /// </summary>
    public static string Coverage(IReadOnlyCollection<PathRow> paths)
    {
        var measured = paths.Count(p => p.Mark != "unmeasured");
        if (measured == 0) return CoverageNotMeasured;
        var checkedBy = paths.Count(p => p.Mark is "checks" or "read");
        if (checkedBy == 0) return paths.Any(p => p.Mark == "runs") ? CoverageVeryLow : CoverageNone;
        // Whole numbers, so 9 of 10 is high and 1 of 2 is medium with no rounding in between.
        return checkedBy * 10 >= measured * 9 ? CoverageHigh : checkedBy * 2 >= measured ? CoverageMedium : CoverageLow;
    }

    /// <summary>The counts behind the word, said once, in an opened row (DESIGN.md rule 3: counts only in a sentence).</summary>
    public static string CoverageSaid(IReadOnlyCollection<PathRow> paths)
    {
        int Count(string mark) => paths.Count(p => p.Mark == mark);
        var measured = paths.Count - Count("unmeasured");
        var notMeasured = Count("unmeasured") switch
        {
            0 => "",
            1 => " 1 more wasn't measured.",
            var u => $" {u} more weren't measured.",
        };
        if (measured == 0) return $"No coverage run has measured the {Plural(paths.Count, "way")} through this code yet.";
        var checkedBy = Count("checks") + Count("read");
        var ways = measured == 1 ? "the 1 measured way through this code" : $"the {measured} measured ways through this code";
        var first = checkedBy == 0 ? $"No test checks {(measured == 1 ? "" : "any of ")}{ways}."
            : $"A test checks {(checkedBy == measured ? (measured == 1 ? "" : "all of ") : $"{checkedBy} of ")}{ways}"
              + (Count("read") > 0 ? $" ({(Count("read") == checkedBy && checkedBy == 1 ? "only" : $"{Count("read")} of them only")} read as checked by an AI, not proven)." : ".");
        var runs = Count("runs");
        var none = Count("none");
        var run = measured == 1 ? "Tests run it without checking what it does" : $"Tests run {runs} of them without checking what {(runs == 1 ? "it does" : "they do")}";
        var bare = measured == 1 ? "It has no test" : $"{none} {(none == 1 ? "has" : "have")} no test";
        var rest = (runs, none) switch
        {
            (0, 0) => "",
            (_, 0) => $" {run}.",
            (0, _) => $" {bare}.",
            _ => $" {run}, and {none} {(none == 1 ? "has" : "have")} no test.",
        };
        return first + rest + notMeasured;
    }

    /// <summary>D709: what could go wrong at a high level, from facts code has: the flow decides who may do it (an access
    /// check or role rule of its own, not the sign-in check every flow shares), it changes saved data, it calls outside.</summary>
    public static IReadOnlyList<string> Risks(TestMap map, FlowRow f)
    {
        var risks = new List<string>();
        if (f.Paths.Any(p => p.Kind == "🔒" && !map.IsShared(p))) risks.Add(RiskAccess);
        if (f.SavesData) risks.Add(RiskData);
        if (f.CallsOutside) risks.Add(RiskOutside);
        return risks;
    }

    public const string RiskAccess = "access", RiskData = "data", RiskOutside = "outside";

    /// <summary>A behaviour's risks in one sentence, or null when it only shows things.</summary>
    public static string? RisksSaid(IReadOnlyList<string> risks)
    {
        // Always in this order, the way D709 words them: data, then who may do it, then outside.
        var words = risks.OrderBy(r => r switch { RiskData => 0, RiskAccess => 1, _ => 2 }).Select(r => r switch
        {
            RiskData => "changes saved data", RiskAccess => "decides who may do it", _ => "talks to services outside the app",
        }).ToList();
        if (words.Count == 0) return null;
        var said = words.Count == 1 ? words[0] : string.Join(", ", words.Take(words.Count - 1)) + " and " + words[^1];
        return char.ToUpperInvariant(said[0]) + said[1..] + ".";
    }

    /// <summary>
    /// D709 (2): code's suggested priority for an area, with its reason, or null for an area with no behaviours of its own.
    /// Critical: a behaviour both changes saved data and decides who may do it; important: one does any of the risks;
    /// not needed: it only shows things; one step lower when tests already check most of it (High coverage).
    /// </summary>
    public static JsonObject? Suggest(TestMap map, AreaRow a, string coverage)
    {
        var behaviours = a.Flows.Where(f => !f.IsShared).Select(f => Risks(map, f)).ToList();
        if (behaviours.Count == 0) return null;
        var both = behaviours.Count(r => r.Contains(RiskData) && r.Contains(RiskAccess));
        var data = behaviours.Count(r => r.Contains(RiskData));
        var access = behaviours.Count(r => r.Contains(RiskAccess));
        var outside = behaviours.Count(r => r.Contains(RiskOutside));
        string call, why;
        if (both > 0)
        {
            call = Critical;
            why = both == 1 ? "A behaviour changes saved data and decides who may do it." : $"{both} behaviours change saved data and decide who may do it.";
        }
        else if (data + access + outside > 0)
        {
            call = Important;
            static string Part(int n, string one, string many) => n == 1 ? $"1 behaviour {one}" : $"{n} behaviours {many}";
            var parts = new List<string>();
            if (data > 0) parts.Add(Part(data, "changes saved data", "change saved data"));
            if (access > 0) parts.Add(Part(access, "decides who may do it", "decide who may do it"));
            if (outside > 0) parts.Add(Part(outside, "talks to services outside the app", "talk to services outside the app"));
            why = (parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1]) + ".";
        }
        else
        {
            call = NotNeeded;
            why = "It only shows things: nothing here changes saved data, decides who may do it or talks to services outside the app.";
        }
        // The row's short form, no counts (DESIGN.md rule 3): the risks the area has, in the same words as a behaviour's.
        var any = new List<string>();
        if (data > 0) any.Add(RiskData);
        if (access > 0) any.Add(RiskAccess);
        if (outside > 0) any.Add(RiskOutside);
        // Two risks in different behaviours must not read as one behaviour doing both (that would be Critical).
        var brief = call == Critical ? "Changes saved data and decides who may do it."
            : any.Count > 1 ? "Some behaviours " + string.Join(" or ", any.Select(r => r switch
              {
                  RiskData => "change saved data", RiskAccess => "decide who may do it", _ => "talk to services outside the app",
              })) + "."
            : RisksSaid(any) ?? "Only shows things.";
        if (coverage == CoverageHigh && call != NotNeeded)
        {
            call = call == Critical ? Important : NotNeeded;
            why += " Tests already check most of it, so one step lower.";
            brief += " Well tested.";
        }
        return new JsonObject { ["call"] = call, ["why"] = why, ["brief"] = brief };
    }

    static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";

    /// <summary>
    /// D708: the Tests page's data. Areas in the index's order with their number, coverage, priority and who set it; each
    /// behaviour (a start flow, never shared code) with its number, words, coverage, own priority and edge cases proposed for
    /// it. An answer is <c>saved</c> when the last commit's <c>answers.yaml</c> holds the same; who and when come from
    /// <c>git blame</c>. Read only.
    /// </summary>
    public static JsonObject Overview(string root)
    {
        var map = Load(root);
        var head = HeadAnswers(root);
        var who = Who(root);
        var words = TestWords.Load(root);
        // Picks only for flows the writer worded: they alone can hold proposals, and picking every flow is slow on a big app.
        var cases = new Dictionary<string, (TestCases.Picks, TestWords.Worded?)>(O);
        foreach (var f in map.Areas.SelectMany(a => a.Flows).Where(f => words.ContainsKey(f.Id)))
            if (TestCases.For(root, f, map.IsShared) is { } p) cases[f.Id] = (p, TestWords.For(words, p));
        var view = new View(map, who, cases);

        JsonObject Answer(Given? now, Given? before)
        {
            var saved = now?.Call == before?.Call && now?.Note == before?.Note;
            var o = new JsonObject { ["saved"] = saved };
            if (saved && now is not null && who.TryGetValue(now.Line, out var b)) { o["by"] = b.Author; o["on"] = b.Date; }
            return o;
        }

        var areas = new JsonArray();
        var waiting = 0;
        foreach (var a in map.Areas)
        {
            var call = map.AreaCalls.GetValueOrDefault(a.Name);
            var paths = Counted(map, a.Flows.SelectMany(f => f.Paths));
            var behaviours = new List<(string Screen, JsonObject Row)>();
            // D710: the button texts on each screen, so a label two buttons share gives way to the function's words.
            var labels = a.Flows.Where(f => !f.IsShared && f.FlowKind is "click" or "job").GroupBy(Screen, O)
                .ToDictionary(g => g.Key, g => (IReadOnlyCollection<string>)[.. g.Select(ScreenLabel)], O);
            for (var i = 0; i < a.Flows.Count; i++)
            {
                var f = a.Flows[i];
                if (f.IsShared) continue;
                var number = $"{a.N}.{i + 1}";
                var own = map.FlowCalls.GetValueOrDefault(f.Id);
                var worded = view.Of(f)?.Words;
                var title = worded is not null && worded.Lines.TryGetValue("B", out var b) ? b : null;
                var flowPaths = Counted(map, f.Paths);
                var proposals = new JsonArray();
                foreach (var pr in Proposals(view, a, f))
                {
                    var n = int.Parse(pr.Tag[1..], CultureInfo.InvariantCulture);
                    var ownKey = pr.Own ? OwnKey(f.Id, n) : CaseKey(f, n);
                    if (pr.Answer is null) waiting++;
                    var c = Answer(pr.Answer, head.Cases.GetValueOrDefault(pr.OfArea ? CaseKey(a, n) : ownKey));
                    // A behaviour's own answer taken back leaves the area's showing, itself unchanged: still not saved.
                    if (pr.OfArea && head.Cases.ContainsKey(ownKey)) c = new JsonObject { ["saved"] = false };
                    c["number"] = $"{number} {pr.Tag}";
                    c["name"] = pr.Name;
                    c["text"] = pr.Text;
                    c["answer"] = pr.Answer?.Call;
                    c["note"] = pr.Answer?.Note;
                    c["ofArea"] = pr.OfArea;
                    c["own"] = pr.Own;
                    c["stale"] = pr.Stale;
                    proposals.Add((JsonNode)c);
                }
                // A behaviour's own answer taken back shows as not saved too, though no proposal of it is left on the page.
                var flowAnswer = Answer(own, head.Flows.GetValueOrDefault(f.Id));
                flowAnswer["number"] = number;
                var screen = Screen(f);
                flowAnswer["name"] = title ?? BehaviourName(f, labels.GetValueOrDefault(screen) ?? []);
                flowAnswer["codeName"] = title is null;
                flowAnswer["screen"] = screen;
                // An FSD sentence only: a link to code the FSD leaves out holds the review's note, not the FSD's words.
                flowAnswer["spec"] = f.Spec.FirstOrDefault(l => l.Quote)?.Sentence;
                // D714 (3): the FSD sections whose sentences link this behaviour, so a section's Tests tab finds its areas.
                flowAnswer["sections"] = new JsonArray([.. f.Spec.Where(l => l.Quote && l.Section is not null)
                    .Select(l => (JsonNode)new JsonObject { ["doc"] = l.Doc, ["section"] = l.Section, ["sentence"] = l.Sentence })]);
                // D713: the three parts, where the writer has worded this behaviour (the same facts as the PM's page).
                if (view.Of(f) is { } worded3) flowAnswer["parts"] = Parts(map, f, worded3.Picks, worded3.Words);
                flowAnswer["coverage"] = Coverage(flowPaths);
                var risks = Risks(map, f);
                flowAnswer["risks"] = new JsonArray([.. risks.Select(r => (JsonNode)r)]);
                flowAnswer["risksSaid"] = RisksSaid(risks);
                flowAnswer["priority"] = own?.Call ?? "";
                flowAnswer["cases"] = proposals;
                behaviours.Add((screen, flowAnswer));
            }
            var area = Answer(call, head.Areas.GetValueOrDefault(a.Name));
            area["number"] = a.N.ToString(CultureInfo.InvariantCulture);
            area["name"] = a.Name;
            area["coverage"] = Coverage(paths);
            area["said"] = CoverageSaid(paths);
            area["priority"] = call?.Call ?? "";
            area["suggested"] = Suggest(map, a, Coverage(paths));
            // D710 (3): by screen, A–Z, pages that open and background jobs last; within a screen, in number order.
            area["behaviours"] = new JsonArray([.. behaviours.OrderBy(x => ScreenRank(x.Screen)).ThenBy(x => x.Screen, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Screen, O)
                .Select(x => (JsonNode)x.Row)]);
            areas.Add((JsonNode)area);
        }

        var unsaved = Differ(map.AreaCalls, head.Areas) + Differ(map.FlowCalls, head.Flows) + Differ(map.CaseCalls, head.Cases);
        return new JsonObject
        {
            ["mapId"] = map.MapId, ["areas"] = areas, ["ranked"] = map.AreaCalls.Count, ["casesWaiting"] = waiting, ["unsaved"] = unsaved,
        };
    }

    /// <summary>
    /// D713: a behaviour's three parts as the PM's page writes them (<c>Page</c>): what the app does (the usual way and each
    /// case it handles, each with its weakest mark: <c>checks</c> tested, <c>runs</c> partly, <c>read</c> read not proven,
    /// <c>none</c> not tested, <c>unmeasured</c>; a guard handled in code is <c>handled</c>), who may do it (the same, for
    /// cases on a 🔒 path and role rules), and what could go wrong beyond the proposed edge cases (those the app already
    /// handles, and kinds judged no real risk). <c>code</c> marks a line still in the code's words. D715: the Input check
    /// and Business rule tags come later; Access is the 🔒 mark.
    /// </summary>
    static JsonObject Parts(TestMap map, FlowRow f, TestCases.Picks p, TestWords.Worded? w)
    {
        JsonObject Rule(string text, bool code, string mark) => new() { ["text"] = text, ["code"] = code, ["mark"] = mark };
        JsonObject Item(string id, string label, string mark) =>
            w is not null && w.Lines.TryGetValue(id, out var said) ? Rule(said, false, mark) : Rule(label, true, mark);
        var does = new JsonArray { (JsonNode)Rule("The usual way, start to finish", false, Weakest(p.Paths["B"])) };
        var access = new JsonArray();
        foreach (var item in p.Items.Where(x => x.Kind == "handled"))
        {
            var paths = p.Paths[item.Id];
            (paths.Any(x => x.Kind == "🔒") ? access : does).Add((JsonNode)Item(item.Id, HandledLabel(item), Weakest(paths)));
        }
        foreach (var item in p.Items.Where(x => x.Kind == "guard")) does.Add((JsonNode)Item(item.Id, item.Code, "handled"));
        foreach (var r in f.Paths.Where(x => x.Rule && !map.IsShared(x))) access.Add((JsonNode)Rule(r.Name, true, r.Mark));
        var handled = new JsonArray();
        foreach (var g in p.Gates.Where(g => g.State == TestCases.Handled))
            handled.Add((JsonNode)new JsonObject
            {
                ["kind"] = TestCases.KindNames[g.Kind],
                ["by"] = string.Join(" ", g.By.Select(id => p.Get(id) is { } it ? (w is not null && w.Lines.TryGetValue(id, out var t) ? t : it.Kind == "handled" ? HandledLabel(it) : it.Code) : id)),
            });
        foreach (var x in w?.Answers.Where(x => x.Said == TestWords.HandledAnswer) ?? [])
            handled.Add((JsonNode)new JsonObject { ["kind"] = TestCases.KindNames[x.Kind], ["by"] = x.Text });
        var quiet = w is null ? [] : p.OpenGates.Select(g => g.Kind).Where(k => w.Of(k)?.Said == TestWords.NoneAnswer).Select(k => TestCases.KindNames[k]).ToList();
        return new JsonObject
        {
            ["does"] = does, ["access"] = access, ["handled"] = handled,
            ["quiet"] = new JsonArray([.. quiet.Select(k => (JsonNode)k)]),
            ["moreHandled"] = p.MoreHandled,
        };
    }

    /// <summary>How many answers differ from the last commit's: changed, new, or taken back.</summary>
    static int Differ(IReadOnlyDictionary<string, Given> now, IReadOnlyDictionary<string, Given> before) =>
        now.Keys.Union(before.Keys, O).Count(k => now.GetValueOrDefault(k) is var n && before.GetValueOrDefault(k) is var b && (n?.Call != b?.Call || n?.Note != b?.Note));

    /// <summary>D708: <c>answers.yaml</c> as last committed; empty when it isn't in a commit (or isn't readable there).</summary>
    static (Dictionary<string, Given> Areas, Dictionary<string, Given> Flows, Dictionary<string, Given> Cases) HeadAnswers(string root)
    {
        // `./`: from this folder, which may sit below the git repo's top (a project in a subfolder).
        if (Git.Run(root, $"show HEAD:./{Folder}/{AnswersName}") is not { } text) return (new(O), new(O), new(O));
        try { return ParseAnswers(text.Split('\n')); }
        catch (StangentException) { return (new(O), new(O), new(O)); }
    }

    /// <summary>The number of answers the dashboard's Save would commit (D708 (3)).</summary>
    public static int Unsaved(string root)
    {
        var (areas, flows, cases) = ReadAnswers(root);
        var head = HeadAnswers(root);
        return Differ(areas, head.Areas) + Differ(flows, head.Flows) + Differ(cases, head.Cases);
    }
}
