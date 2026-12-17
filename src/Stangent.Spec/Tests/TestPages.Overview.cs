using System.Globalization;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Spec.Fsd;

namespace Stangent.Spec.Tests;

/// <summary>
/// D708: what the dashboard's Tests page shows, from the same map <c>tests map</c> reads, so the page decides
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

    /// <summary>
    /// D740 (1): the counts behind the word, said once, in plain words (DESIGN.md rule 3: counts only in a sentence): how many
    /// ways the code can go, how many tests prove work (checked), pass through without checking the result (run), never try
    /// (no test), and how many couldn't be measured. A way only read as checked by an AI (D534) is said apart: not proven.
    /// "This code can go 172 ways. Tests prove 2 of them work, pass through 13 without checking the result, and never try
    /// 123. The other 34 couldn't be measured."
    /// </summary>
    public static string CoverageSaid(IReadOnlyCollection<PathRow> paths)
    {
        int Count(string mark) => paths.Count(p => p.Mark == mark);
        var total = paths.Count;
        var one = total == 1;
        if (total == 0) return "No ways through this code were found yet.";
        var first = one ? "This code can go 1 way." : $"This code can go {total} ways.";
        var unmeasured = Count("unmeasured");
        if (unmeasured == total)
            return first + (one ? " It hasn't been measured by a coverage run yet." : " None of them has been measured by a coverage run yet.");
        var (proved, read, runs, none) = (Count("checks"), Count("read"), Count("runs"), Count("none"));
        // Each count once, in this order; the first says "of them" so the rest read as parts of the same whole, and a count
        // that is every measured way says so ("all 3", "any of the 3").
        // "all 3" only when that one kind is every way there is: with some unmeasured, "all 2" of 7 would mislead.
        var only = new[] { proved, runs, none }.Count(n => n > 0) == 1 && read == 0 && unmeasured == 0;
        var verbs = new List<string>();
        string Of(int n, bool any = false) => one ? "it" : only ? (any ? $"any of the {n}" : $"all {n}")
            : verbs.Count == 0 ? $"{n} of them" : n.ToString(CultureInfo.InvariantCulture);
        if (proved > 0) verbs.Add(one ? "prove it works" : $"prove {Of(proved)} work{(proved == 1 ? "s" : "")}");
        if (runs > 0) verbs.Add($"pass through {Of(runs)} without checking the result");
        if (none > 0) verbs.Add($"never try {Of(none, any: true)}");
        var said = first;
        if (verbs.Count > 0)
            said += " Tests " + (verbs.Count == 1 ? verbs[0] : string.Join(", ", verbs.Take(verbs.Count - 1)) + ", and " + verbs[^1]) + ".";
        if (read > 0)
            said += one ? " An AI read its test as checking it, but that isn't proven."
                : $" For {read} {(verbs.Count > 0 ? "more" : "of them")}, an AI read the {(read == 1 ? "test as checking it" : "tests as checking them")}, but that isn't proven.";
        if (unmeasured > 0) said += unmeasured == 1 ? " The other one couldn't be measured." : $" The other {unmeasured} couldn't be measured.";
        return said;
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

    /// <summary>D740 (2): a risk in the plain words every sentence uses ("saves data", "checks who's allowed").</summary>
    static string RiskWord(string risk, bool many = false) => risk switch
    {
        RiskData => many ? "save data" : "saves data",
        RiskAccess => many ? "check who's allowed" : "checks who's allowed",
        _ => many ? "talk to services outside the app" : "talks to services outside the app",
    };

    static string Joined(IReadOnlyList<string> words) =>
        words.Count == 1 ? words[0] : string.Join(", ", words.Take(words.Count - 1)) + " and " + words[^1];

    /// <summary>Data, then who's allowed, then outside: the order every sentence says them in.</summary>
    static IEnumerable<string> InOrder(IEnumerable<string> risks) => risks.OrderBy(r => r switch { RiskData => 0, RiskAccess => 1, _ => 2 });

    /// <summary>D740 (2): why a behaviour is worth testing, in one sentence ("Worth testing: it saves data and checks who's
    /// allowed."), or null when it only shows things.</summary>
    public static string? RisksSaid(IReadOnlyList<string> risks) =>
        risks.Count == 0 ? null : "Worth testing: it " + Joined([.. InOrder(risks).Select(r => RiskWord(r))]) + ".";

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
            why = both == 1 ? "A behaviour saves data and checks who's allowed." : $"{both} behaviours save data and check who's allowed.";
        }
        else if (data + access + outside > 0)
        {
            call = Important;
            static string Part(int n, string risk) => n == 1 ? $"1 behaviour {RiskWord(risk)}" : $"{n} behaviours {RiskWord(risk, many: true)}";
            var parts = new List<string>();
            if (data > 0) parts.Add(Part(data, RiskData));
            if (access > 0) parts.Add(Part(access, RiskAccess));
            if (outside > 0) parts.Add(Part(outside, RiskOutside));
            why = Joined(parts) + ".";
        }
        else
        {
            call = NotNeeded;
            why = "It only shows things: nothing here saves data, checks who's allowed or talks to services outside the app.";
        }
        // The row's short form, no counts (DESIGN.md rule 3): the risks the area has, in the same words as a behaviour's.
        var any = new List<string>();
        if (data > 0) any.Add(RiskData);
        if (access > 0) any.Add(RiskAccess);
        if (outside > 0) any.Add(RiskOutside);
        static string Upper(string s) => char.ToUpperInvariant(s[0]) + s[1..];
        // Two risks in different behaviours must not read as one behaviour doing both (that would be Critical).
        var brief = call == Critical ? "Saves data and checks who's allowed."
            : any.Count > 1 ? "Some behaviours " + string.Join(" or ", any.Select(r => RiskWord(r, many: true))) + "."
            : any.Count == 1 ? Upper(RiskWord(any[0])) + "."
            : "Only shows things.";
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
    /// D708: the Tests page's data. Areas in the map's order with their number, coverage, priority and who set it; each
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
        // D791: every behaviour's, worded by the writer or not, so its rules show without a paid step.
        var cases = new Dictionary<string, (TestCases.Picks, TestWords.Worded?)>(O);
        foreach (var f in map.Areas.SelectMany(a => a.Flows).Where(f => !f.IsShared))
            if (TestCases.For(root, f, map.IsShared) is { } p) cases[f.Id] = (p, TestWords.For(words, p));
        var view = new View(map, who, cases);

        JsonObject Answer(Given? now, Given? before)
        {
            var saved = now?.Call == before?.Call && now?.Note == before?.Note;
            var o = new JsonObject { ["saved"] = saved };
            if (saved && now is not null && who.TryGetValue(now.Line, out var b)) { o["by"] = b.Author; o["on"] = b.Date; }
            return o;
        }

        // D757, D768: a feature's rank, as an area is sent. A section's standing is that of what its own sentences link to (D754: the rest
        // is covered by nothing), but the rank, and so code's suggestion, is for all of it.
        var flows = map.Areas.SelectMany(a => a.Flows).Where(f => !f.IsShared).ToList();
        JsonObject RankRow(string number, Given? call, Given? before, string name, List<FlowRow> its, List<FlowRow>? said = null)
        {
            var row = Answer(call, before);
            row["number"] = number;
            row["priority"] = call?.Call ?? "";
            foreach (var (k, v) in Standing(map, new AreaRow(0, name, "", said is { Count: > 0 } ? said : its))) row[k] = v?.DeepClone();
            row["suggested"] = Standing(map, new AreaRow(0, name, "", its))["suggested"]?.DeepClone();
            return row;
        }
        JsonArray SectionRanks()
        {
            var rows = new JsonArray();
            foreach (var s in map.Sections)
            {
                var its = flows.Where(f => map.Covers(s, f)).ToList();
                if (its.Count == 0) continue;
                var row = RankRow(s.Key, map.SectionCalls.GetValueOrDefault(s.Key), head.Sections.GetValueOrDefault(s.Key), s.Label, its, [.. its.Where(f => IsIn(f, s))]);
                row["doc"] = s.Doc;
                row["section"] = s.Id;
                rows.Add((JsonNode)row);
            }
            return rows;
        }

        var areas = new JsonArray();
        var waiting = 0;
        var fits = Fits(map);
        var groups = map.Features;
        var marks = Groups.TestMarks.Build(root, map, groups);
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
                    // D742: how much it matters as code or the AI judged it, and why; null when worded before weights. The PM's answer says it for good (D774).
                    c["weight"] = pr.Weight?.Weight;
                    c["weightWhy"] = pr.Weight?.Why;
                    c["weightBy"] = pr.Weight?.By;
                    proposals.Add((JsonNode)c);
                }
                // A behaviour's own answer taken back shows as not saved too, though no proposal of it is left on the page.
                var flowAnswer = Answer(own, head.Flows.GetValueOrDefault(f.Id));
                flowAnswer["number"] = number;
                var screen = Screen(f);
                flowAnswer["name"] = title ?? BehaviourName(f, labels.GetValueOrDefault(screen) ?? []);
                flowAnswer["codeName"] = title is null;
                // D717: the writer's short name for the card, when it gave one that passed; the opened card shows `name` in full.
                flowAnswer["shortName"] = view.Of(f)?.Words?.Name;
                flowAnswer["screen"] = screen;
                // An FSD sentence only: a link to code the FSD leaves out holds the review's note, not the FSD's words.
                flowAnswer["spec"] = f.Spec.FirstOrDefault(l => l.Quote)?.Sentence;
                // D714 (3): the FSD sections whose sentences link this behaviour, so a section's Tests tab finds its areas.
                // D754: they alone list it; a link the PM said doesn't match is none.
                flowAnswer["sections"] = new JsonArray([.. Linked(f)
                    .Select(l => (JsonNode)new JsonObject { ["doc"] = l.Doc, ["section"] = l.Section, ["sentence"] = l.Sentence })]);
                // D755: no sentence links it: the sections it looks like it belongs to, and why; a suggestion, never a link.
                flowAnswer["id"] = f.Id;
                var fit = fits.GetValueOrDefault(f.Id);
                flowAnswer["fits"] = new JsonArray([.. (fit?.Sections ?? []).Select(s => (JsonNode)new JsonObject { ["doc"] = s.Doc, ["section"] = s.Id })]);
                flowAnswer["fitWhy"] = fit?.Why;
                // D761: the feature it belongs to and why, as the grouping step decided; null when undecided, or when it belongs nowhere.
                var place = groups.Places[f.Id];
                flowAnswer["group"] = place.Group?.Id;
                flowAnswer["grouped"] = place.Decided;
                flowAnswer["groupWhy"] = place.Why;
                // D762: what a ruling means for its tests, until the app's code changes with them.
                if (marks.TryGetValue(f.Id, out var mark)) flowAnswer["testMark"] = mark.ToJson();
                // D757, D768: the rank it takes without one of its own, and whose: its section's or feature's, else its area's.
                var inherited = map.Inherited(a, f);
                flowAnswer["inherits"] = inherited.Call;
                flowAnswer["inheritsFrom"] = inherited.From is null ? null : inherited.Section is not null ? "section" : inherited.Feature is not null ? "feature" : "area";
                // D713, D791: the three parts, in the writer's words where it has worded this behaviour, else in the code's.
                if (view.Of(f) is { } picked) flowAnswer["parts"] = Parts(map, f, picked.Picks, picked.Words, number, head.Rules);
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
            // D754, D761: what's left of the part once its behaviours sit with their features: worded alone.
            area["left"] = Standing(map, a with { Flows = [.. a.Flows.Where(f => f.IsShared || groups.Places[f.Id].Group is null)] });
            // D710 (3): by screen, A–Z, pages that open and background jobs last; within a screen, in number order.
            area["behaviours"] = new JsonArray([.. behaviours.OrderBy(x => ScreenRank(x.Screen)).ThenBy(x => x.Screen, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Screen, O)
                .Select(x => (JsonNode)x.Row)]);
            areas.Add((JsonNode)area);
        }

        var unsaved = Differ(map.AreaCalls, head.Areas) + Differ(map.SectionCalls, head.Sections) + Differ(map.FeatureCalls, head.Features) + Differ(map.FlowCalls, head.Flows) + Differ(map.CaseCalls, head.Cases) + Differ(map.RuleCalls, head.Rules);
        return new JsonObject
        {
            ["mapId"] = map.MapId, ["areas"] = areas, ["sections"] = SectionRanks(),
            // D761: the features, in the order a page lists them; `section` is null for one the FSD has no section for.
            ["groups"] = new JsonArray([.. groups.Groups.Select(g => (JsonNode)new JsonObject
            {
                ["id"] = g.Id, ["title"] = g.Title, ["doc"] = g.Section?.Doc, ["section"] = g.Section?.Id, ["screen"] = g.Screen, ["menu"] = g.Menu, ["part"] = g.Part,
                // D768: the rank of one the FSD has no section for; a section's is in `sections`.
                ["rank"] = g.Section is null && flows.Where(f => map.FeatureOf(f)?.Id == g.Id).ToList() is { Count: > 0 } its
                    ? RankRow(Groups.OwnRulings.Feature + g.Id, map.FeatureCalls.GetValueOrDefault(g.Id), head.Features.GetValueOrDefault(g.Id), g.Title, its) : null,
            })]),
            ["ranked"] = map.AreaCalls.Count, ["casesWaiting"] = waiting, ["unsaved"] = unsaved,
        };
    }

    /// <summary>How well tests cover a set of behaviours, in a word and a sentence, with code's suggested priority.</summary>
    static JsonObject Standing(TestMap map, AreaRow of)
    {
        var paths = Counted(map, of.Flows.SelectMany(f => f.Paths));
        return new JsonObject { ["coverage"] = Coverage(paths), ["said"] = CoverageSaid(paths), ["suggested"] = Suggest(map, of, Coverage(paths)) };
    }

    /// <summary>
    /// D713: a behaviour's three parts as the PM's page writes them (<c>Page</c>): what the app does (the usual way and each
    /// case it handles, each with its weakest mark: <c>checks</c> tested, <c>runs</c> partly, <c>read</c> read not proven,
    /// <c>none</c> not tested, <c>unmeasured</c>; a guard handled in code is <c>handled</c>), who may do it (the same, for
    /// cases on a 🔒 path and role rules), and what could go wrong beyond the proposed edge cases (those the app already
    /// handles, and kinds judged no real risk). <c>code</c> marks a line still in the code's words. D715: each rule's tag,
    /// <c>access</c>, <c>input</c> or <c>business</c> (<see cref="TagOf(IReadOnlyCollection{PathRow})"/>); an access guard sits with who may do it.
    /// </summary>
    static JsonObject Parts(TestMap map, FlowRow f, TestCases.Picks p, TestWords.Worded? w, string number, IReadOnlyDictionary<string, Given> saved)
    {
        // D715: each rule with its tag (none on the usual way, which is no rule).
        // D773: and the PM's own priority on it, with the number an answer names it by.
        JsonObject Rule(string key, string text, bool code, string mark, string? tag)
        {
            var call = map.RuleCalls.GetValueOrDefault(key)?.Call;
            return new() { ["text"] = text, ["code"] = code, ["mark"] = mark, ["tag"] = tag, ["number"] = $"{number} {RuleTag(key)}", ["priority"] = call ?? "", ["saved"] = call == saved.GetValueOrDefault(key)?.Call };
        }
        // D791: what the writer hasn't worded is said from a fixed table, or stays in the code's words.
        JsonObject Own(string key, string label, string mark, string tag) { var (text, code) = Plain(label); return Rule(key, text, code, mark, tag); }
        JsonObject Item(string key, string id, string label, string mark, string tag) =>
            w is not null && w.Lines.TryGetValue(id, out var said) ? Rule(key, said, false, mark, tag) : Own(key, label, mark, tag);
        var does = new JsonArray { (JsonNode)Rule(RuleKey(f.Id, UsualWay), "The usual way, start to finish", false, Weakest(p.Paths["B"]), null) };
        var access = new JsonArray();
        foreach (var item in p.Items.Where(x => x.Kind == "handled"))
        {
            var paths = p.Paths[item.Id];
            var tag = TagOf(paths);
            (tag == TagAccess ? access : does).Add((JsonNode)Item(RuleKey(f.Id, RuleName(paths[0])), item.Id, HandledLabel(item), Weakest(paths), tag));
        }
        // D791: unworded, a check on who may do it that other flows share is listed as itself, with its own mark, in place of the guard code made of it.
        var shared = f.Paths.Where(x => !x.Main && map.IsShared(x)).ToList();
        foreach (var item in p.Items.Where(x => x.Kind == "guard" && (w is not null || TagOf(x) != TagAccess))) (TagOf(item) == TagAccess ? access : does).Add((JsonNode)Item(GuardKey(f, item), item.Id, item.Code, "handled", TagOf(item)));
        // The endpoint is named only to tell two of the same rule apart.
        foreach (var g in f.Paths.Where(x => x.Rule && !map.IsShared(x)).GroupBy(x => WhoMay(x.Name), O))
            foreach (var r in g) access.Add((JsonNode)Own(RuleKey(f.Id, RuleName(r)), g.Count() == 1 ? g.Key : r.Name, r.Mark, TagAccess));
        var asItself = w is null ? shared.Where(x => x.Kind == "🔒").GroupBy(x => Plain(RuleName(x)).Text, O).ToList() : [];
        foreach (var g in asItself)
            access.Add((JsonNode)new JsonObject { ["text"] = g.Key, ["code"] = Plain(RuleName(g.First())).Code, ["mark"] = Weakest([.. g]), ["tag"] = TagAccess });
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
            // What is not listed, counted (rule 10): checks other parts of the app share.
            ["moreShared"] = shared.Count - asItself.Sum(g => g.Count()),
            // D791: an AI has worded it, so its edge cases were looked for; false says nothing about them.
            ["worded"] = w is not null,
            // Rule 10: the writer's answers the code check refused twice, or that never came.
            ["dropped"] = w?.Dropped ?? 0,
        };
    }

    /// <summary>A role rule without the endpoint it stands on.</summary>
    static string WhoMay(string rule) => rule.Split(" may run ")[0];

    /// <summary>How many answers differ from the last commit's: changed, new, or taken back.</summary>
    static int Differ(IReadOnlyDictionary<string, Given> now, IReadOnlyDictionary<string, Given> before) =>
        now.Keys.Union(before.Keys, O).Count(k => now.GetValueOrDefault(k) is var n && before.GetValueOrDefault(k) is var b && (n?.Call != b?.Call || n?.Note != b?.Note));

    /// <summary>D708: <c>answers.yaml</c> as last committed; empty when it isn't in a commit (or isn't readable there).</summary>
    static AnswerSet HeadAnswers(string root)
    {
        // `./`: from this folder, which may sit below the git repo's top (a project in a subfolder).
        if (Git.Run(root, $"show HEAD:./{Folder}/{AnswersName}") is not { } text) return new AnswerSet();
        try { return ParseAnswers(text.Split('\n')); }
        catch (StangentException) { return new AnswerSet(); }
    }

    /// <summary>The number of answers the dashboard's Save would commit (D708 (3)).</summary>
    public static int Unsaved(string root)
    {
        var now = ReadAnswers(root);
        var head = HeadAnswers(root);
        return Differ(now.Areas, head.Areas) + Differ(now.Sections, head.Sections) + Differ(now.Features, head.Features) + Differ(now.Flows, head.Flows) + Differ(now.Cases, head.Cases) + Differ(now.Rules, head.Rules);
    }
}
