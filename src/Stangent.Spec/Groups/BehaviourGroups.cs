using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Spec.Tests;

namespace Stangent.Spec.Groups;

/// <summary>
/// D761: the one step that says which feature each behaviour of the app belongs to, with its tests, so that everything reading
/// it (the dashboard first) only displays the answer. Code decides, the same every run, and says why; what it can't decide is
/// decided once by an AI (<see cref="GroupDecider"/>), else listed as undecided, never guessed. A person's answer in <c>specs/groups.yaml</c> wins over both. A group is a section of
/// the FSD, or a feature of the app no section is about: being in a group never says the FSD covers a behaviour (D754).
/// </summary>
public static partial class BehaviourGroups
{
    public const string AnswersFile = "specs/groups.yaml";
    /// <summary>The answer that a behaviour truly belongs to no feature.</summary>
    public const string Nowhere = "nowhere";
    const string Sentence = "sentence", Code = "code", Ai = "ai", Person = "person";
    static readonly StringComparer O = StringComparer.Ordinal;

    /// <summary>One feature. <paramref name="Section"/>: the FSD section it is, else null for one the FSD has no section for;
    /// then <paramref name="Screen"/> and <paramref name="Menu"/> say where the app has it, and <paramref name="Part"/> that its
    /// title is a part of the app's code name.</summary>
    public sealed record Group(string Id, string Title, TestPages.SectionRow? Section, string? Screen = null, string? Menu = null, bool Part = false)
    {
        /// <summary>Its name with where the app has it, which tells two of one name apart: "Metadata Controls (Settings, under Server)".</summary>
        public string Label => Screen is null ? Title : $"{Title} ({Screen}{(Menu is null ? "" : $", under {Menu}")})";
    }

    /// <summary>Where one behaviour belongs. <paramref name="Group"/> null: nowhere when <paramref name="By"/> says who decided so,
    /// else undecided.</summary>
    public sealed record Place(Group? Group, string? By, string Why)
    {
        /// <summary>The only groups it could be, by id, when code narrowed an undecided one down.</summary>
        public IReadOnlyList<string> Could { get; init; } = [];
        public bool Decided => By is not null;
    }

    /// <summary>Every start flow's place, by its id, and the groups that hold one: the FSD's sections in its order, then the app's
    /// other features by the screen and menu heading they sit under, then by title.</summary>
    /// <param name="Others">Every feature the FSD has no section for, one that holds nothing included: what can be answered.</param>
    public sealed record Result(IReadOnlyDictionary<string, Place> Places, IReadOnlyList<Group> Groups, IReadOnlyList<Group> Others)
    {
        /// <summary>D762: where each ruling on code no FSD section covers belongs, by <see cref="TestPages.RulingKey"/>.</summary>
        public IReadOnlyDictionary<string, RulingPlace> Rulings { get; init; } = new Dictionary<string, RulingPlace>(StringComparer.Ordinal);

        /// <summary>D762: the feature a behaviour was in when the PM put that whole feature into the FSD.</summary>
        public IReadOnlyDictionary<string, Group> CameWith { get; init; } = new Dictionary<string, Group>(StringComparer.Ordinal);

        /// <summary>Every behaviour of a feature, by its id, in the app's order.</summary>
        public IEnumerable<string> In(string group) => Places.Where(p => p.Value.Group?.Id == group).Select(p => p.Key);
    }

    /// <summary>D762: the feature a ruling sits with. <paramref name="Feature"/>: its own feature's id when the PM put that whole feature
    /// into the FSD, so it goes with that answer; <paramref name="Group"/> is then the section the sentence went into.</summary>
    public sealed record RulingPlace(Group? Group, string Why, string? Feature = null);

    public static Result Build(string root, TestPages.TestMap map)
    {
        var fits = TestPages.Fits(map);
        var sections = map.Sections.ToDictionary(s => s.Key, s => new Group(s.Key, s.Label, s), O);
        var starts = map.Areas.SelectMany(a => a.Flows.Where(f => !f.IsShared).Select(f => (Area: a, Flow: f))).ToList();
        var parts = PartsWithAScreen(map);
        var places = new Dictionary<string, Place>(O);
        // Every tab is a feature, one nothing is on yet included, unless a section has its title; then the parts code finds.
        var app = map.AllTabs.Where(t => Fsd.FsdReview.PageSection(t.Title, map.Sections.Where(s => s.HasText).Select(s => (s.Key, s.Title))) is null).Select(OfTab).DistinctBy(g => g.Id).ToList();
        foreach (var (a, f) in starts) places[f.Id] = ByCode(a, f);
        app = [.. app.Concat(places.Values.Select(p => p.Group).OfType<Group>().Where(g => g.Section is null)).DistinctBy(g => g.Id)];
        // An AI's answer counts only where code still has none, while the behaviour reads as it did and the feature is still there.
        var kept = GroupDecider.Load(root);
        foreach (var (_, f) in starts.Where(x => !places[x.Flow.Id].Decided && kept.ContainsKey(x.Flow.Id)))
        {
            var (hash, group, name, why) = kept[f.Id];
            if (GroupDecider.About(root, f, places[f.Id].Could).Hash != hash) continue;
            var to = name is not null ? ByName(name) : group is null ? null : sections.GetValueOrDefault(group) ?? app.FirstOrDefault(g => g.Id == group);
            if (to is not null || name is null && group is null) places[f.Id] = new Place(to, Ai, why);
        }
        foreach (var (id, named) in ReadAnswers(root))
        {
            if (!places.ContainsKey(id)) throw new StangentException("bad_groups", $"{AnswersFile}: the app has no behaviour {id} any more: take its line out.");
            places[id] = named == Nowhere ? new Place(null, Person, "A person said it belongs to no feature.") : new Place(Named(named), Person, "A person put it here.");
        }

        // D762: a feature the PM gave a sentence is that section's from then on, with everything in it.
        var cameWith = new Dictionary<string, Group>(O);
        foreach (var (id, p) in places.Where(x => x.Value.Group is { Section: null } g && InFsd(g.Id) is not null).ToList())
        {
            cameWith[id] = p.Group!;
            places[id] = new Place(InFsd(p.Group!.Id), Person, $"The PM added \u201c{p.Group.Title}\u201d to the FSD in this section.");
        }
        var rulings = new Dictionary<string, RulingPlace>(O);
        foreach (var r in map.Rulings.Where(r => r.Section is null)) rulings[r.Key] = OfRuling(r);

        var used = places.Values.Select(p => p.Group).Concat(rulings.Values.Select(r => r.Group)).OfType<Group>().DistinctBy(g => g.Id).ToList();
        var order = map.Sections.Select((s, i) => (s.Key, i)).ToDictionary(x => x.Key, x => x.i, O);
        return new Result(places, [.. used.OrderBy(g => g.Section is null ? int.MaxValue : order[g.Id])
            .ThenBy(g => g.Screen is null).ThenBy(g => g.Screen, O).ThenBy(g => g.Menu is null).ThenBy(g => g.Menu, O).ThenBy(g => g.Title, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Id, O)], app) { Rulings = rulings, CameWith = cameWith };

        Group? InFsd(string feature) => map.FeatureSections.TryGetValue(feature, out var key) ? sections.GetValueOrDefault(key) : null;

        // D762: by what the entry links to, never by its words: its feature itself, its behaviour, the tab it is on, or the screen it is on
        // when that screen is one feature. One that links to none of these goes with the behaviours that start in its folder, when they
        // are all of one feature.
        RulingPlace OfRuling(TestPages.RulingRow r)
        {
            if (r.KeyLink?.StartsWith(OwnRulings.Feature, StringComparison.Ordinal) == true)
                return app.FirstOrDefault(g => g.Id == r.KeyLink[OwnRulings.Feature.Length..]) is { } itself
                    ? new RulingPlace(itself, "It is the answer on this feature.") : new RulingPlace(null, "The app has no such feature any more.");
            if (r.LinkKind == "flow" && places.TryGetValue(r.LinkId, out var of)) return At(cameWith.GetValueOrDefault(r.LinkId) ?? of.Group, "The behaviour it is about is here.");
            if (r.LinkKind == "screen" && r.Page is { } page)
            {
                if (app.FirstOrDefault(g => g.Id == r.LinkId + page && InFsd(g.Id) is not null) is { } added) return At(added, "It's on this tab.");
                // A tab named other than its section ("General" for "General settings") is that section's when all it does is.
                var on = map.Tabs.Where(t => t.Value.Key == r.LinkId + page).Select(t => places[t.Key].Group).DistinctBy(g => g?.Id).ToList();
                if (on is [{ Section: not null } same]) return new RulingPlace(same, "It's on the tab where everything the app does is this section's.");
                if (app.FirstOrDefault(g => g.Id == r.LinkId + page) is { } tab) return At(tab, "It's on this tab.");
                if (Fsd.FsdReview.PageSection(r.PageTitle, map.Sections.Where(s => s.HasText && s.Doc == r.Doc).Select(s => (s.Key, s.Title))) is { } titled) return new RulingPlace(sections[titled], "It's on the tab with this section's name.");
            }
            if (r.LinkKind == "screen" && r.Page is null && !map.AllTabs.Any(t => t.Key.StartsWith(r.LinkId + "#", StringComparison.Ordinal))
                && starts.Where(x => x.Flow.FlowKind == "screen-opens" && x.Flow.Point == r.LinkId).Select(x => places[x.Flow.Id].Group).OfType<Group>().FirstOrDefault() is { } screen)
                return At(screen, "It's on this feature's screen.");
            // A control drawn on several tabs is part of each; listed once, on the first, where it goes with that feature's answer.
            if (r.LinkKind == "screen" && r.Page is null && r.Evidence.Select(e => map.LineTabs.GetValueOrDefault(e)).FirstOrDefault(t => t is { Count: > 0 }) is { } tabs
                && tabs.Select(t => app.FirstOrDefault(g => g.Id == t.Key)).OfType<Group>().FirstOrDefault() is { } first)
                return At(first, $"It's on {tabs.Count} tabs, {string.Join(" and ", tabs.Select(t => t.Menu is null ? t.Title : $"{t.Title} (under {t.Menu})"))}: listed here, once.");
            var folders = r.Evidence.Select(TestPages.FolderOf).OfType<string>().ToHashSet(O);
            var near = starts.Where(x => x.Flow.Home is { Length: > 0 } home && folders.Contains(home.Replace('\\', '/'))).Select(x => places[x.Flow.Id].Group?.Id).Distinct().ToList();
            return near is [{ } only] ? At(places.Values.First(p => p.Group?.Id == only).Group, "The behaviours in the same folder are here.")
                : new RulingPlace(null, near.Count > 1 ? "The behaviours in the same folder belong to several features." : "It links to nothing that belongs to one feature.");
        }

        RulingPlace At(Group? g, string why) => g is { Section: null } && InFsd(g.Id) is { } into ? new RulingPlace(into, why, g.Id)
            : g is null ? new RulingPlace(null, "The behaviour it is about belongs to no feature.") : new RulingPlace(g, why);

        static Group OfTab(TestPages.TabRow tab) => new(tab.Key, tab.Title, null, tab.Screen, tab.Menu);

        Place ByCode(TestPages.AreaRow a, TestPages.FlowRow f)
        {
            var linked = TestPages.Linked(f).Select(l => TestPages.SectionKey(l.Doc, l.Section!)).FirstOrDefault(sections.ContainsKey);
            if (linked is not null) return new Place(sections[linked], Sentence, "A sentence of this section links to it.");
            // Two sections that fit say which two; the one tab it is on says which feature.
            if (fits.TryGetValue(f.Id, out var fit) && (fit.Sections.Count == 1 || !map.Tabs.ContainsKey(f.Id)))
                return fit.Sections.Count == 1 ? new Place(sections[fit.Sections[0].Key], Code, fit.Why)
                    : new Place(null, null, $"It could be {string.Join(" or ", fit.Sections.Select(s => s.Label))}.") { Could = [.. fit.Sections.Select(s => s.Key)] };
            if (map.Tabs.TryGetValue(f.Id, out var tab))
                return new Place(OfTab(tab), Code, "It's on this tab, and no section of the FSD is about it.");
            if (map.OnTabs.TryGetValue(f.Id, out var on) && on.All(t => app.Any(g => g.Id == t.Key)))
                return new Place(null, null, $"It's on {on.Count} tabs: {string.Join(" and ", on.Select(t => t.Menu is null ? t.Title : $"{t.Title} (under {t.Menu})"))}.") { Could = [.. on.Select(t => t.Key)] };
            if (parts.Contains(a.Name))
                return new Place(new Group("part " + a.Name, a.Name, null, Part: true), Code, "It's in this part of the app, and no section of the FSD is about it.");
            return new Place(null, null, "Its code, screen and tab don't say which feature it belongs to.");
        }

        Group Named(string named)
        {
            if (SectionRx().Match(named) is { Success: true } m)
            {
                var hits = map.Sections.Where(s => s.Id == m.Groups["id"].Value && (!m.Groups["doc"].Success || s.Doc == m.Groups["doc"].Value)).ToList();
                return hits.Count == 1 ? sections[hits[0].Key]
                    : throw new StangentException("bad_groups", $"{AnswersFile}: {(hits.Count == 0 ? $"there's no FSD section {named}" : $"{hits.Count} FSDs have a section {named}: put the FSD's name before it")}.");
            }
            var known = app.Where(g => g.Id == named).Concat(app.Where(g => string.Equals(g.Title, named, StringComparison.OrdinalIgnoreCase))).DistinctBy(g => g.Id).ToList();
            if (known.Count > 1 && known[0].Id != named)
                throw new StangentException("bad_groups", $"{AnswersFile}: {known.Count} features are called '{named}': name one by its id, {string.Join(" or ", known.Select(g => $"'{g.Id}'"))}.");
            // A name no feature has yet makes one.
            return known.Count > 0 ? known[0] : ByName(named);
        }

        // One feature however its name is capitalised, by an AI or a person: the first one's words.
        Group ByName(string name)
        {
            var id = "named " + name.ToLowerInvariant();
            if (app.FirstOrDefault(g => g.Id == id) is { } there) return there;
            app.Add(new Group(id, name, null));
            return app[^1];
        }
    }

    /// <summary>
    /// D762: whether <c>fsd.scope</c> leaves a feature out of the FSD already: its tab, or every screen that opens in it, is one the
    /// scope doesn't name. Nothing is asked about it then. A feature with no screen (a job, a search box) is never left out this way.
    /// </summary>
    public static bool LeftOut(TestPages.TestMap map, Result result, Group feature, IReadOnlyList<string> scope)
    {
        static string RouteOf(string screen) => screen[(screen.IndexOf('|') + 1)..];
        if (map.AllTabs.Any(t => t.Key == feature.Id) && feature.Id.LastIndexOf('#') is var at and > 0)
            return !Fsd.FsdReview.RouteInScope(scope, RouteOf(feature.Id[..at])) || !Fsd.FsdReview.PageInScope(scope, RouteOf(feature.Id[..at]), feature.Id[at..]);
        var its = result.In(feature.Id).ToHashSet(O);
        var screens = map.Areas.SelectMany(a => a.Flows).Where(f => its.Contains(f.Id) && f.FlowKind == "screen-opens" && f.Point is not null).Select(f => RouteOf(f.Point!)).ToList();
        return screens.Count > 0 && !screens.Any(s => Fsd.FsdReview.RouteInScope(scope, s));
    }

    /// <summary>The parts of the app that are one feature by themselves: one has a screen of its own, not one whose screen shows
    /// several tabs (each is a feature), nor one named as an FSD heading, which would be a second place for the same thing.</summary>
    static HashSet<string> PartsWithAScreen(TestPages.TestMap map) =>
        [.. map.Areas.Where(a => a.Flows.Any(f => f.FlowKind == "screen-opens") && !a.Flows.Any(f => map.Tabs.ContainsKey(f.Id))
            && !map.Sections.Any(s => TestPages.SameName(s.Title, a.Name))).Select(a => a.Name)];

    /// <summary><c>specs/groups.yaml</c>: <c>behaviours:</c>, then a line each: <c>  click-x: 'S-0012'</c>, a feature's name or id,
    /// or <c>nowhere</c>.</summary>
    static Dictionary<string, string> ReadAnswers(string root)
    {
        var answers = new Dictionary<string, string>(O);
        var path = Path.Combine(root, AnswersFile);
        if (!File.Exists(path)) return answers;
        var n = 0;
        foreach (var raw in File.ReadAllLines(path))
        {
            n++;
            var line = raw.TrimEnd();
            if (line.Length == 0 || line.TrimStart().StartsWith('#') || line == "behaviours:") continue;
            var m = AnswerRx().Match(line);
            if (!m.Success) throw new StangentException("bad_groups", $"{AnswersFile} line {n} isn't `  <behaviour>: '<feature>'`: {line}");
            if (!answers.TryAdd(m.Groups["id"].Value, (m.Groups["q"].Success ? m.Groups["q"].Value.Replace("''", "'", StringComparison.Ordinal) : m.Groups["p"].Value).Trim()))
                throw new StangentException("bad_groups", $"{AnswersFile} line {n}: {m.Groups["id"].Value} has an answer already.");
        }
        return answers;
    }

    /// <summary><c>stangent groups</c>: every feature with its behaviours, who decided each and why, and what is undecided.</summary>
    public static JsonObject Report(string root)
    {
        var map = TestPages.Load(root);
        var result = Build(root, map);
        var names = map.Areas.SelectMany(a => a.Flows).Where(f => !f.IsShared).ToDictionary(f => f.Id, f => f.Name, O);
        JsonArray Of(Func<Place, bool> which) => [.. result.Places.Where(p => which(p.Value)).OrderBy(p => p.Key, O)
            .Select(p => (JsonNode)new JsonObject { ["id"] = p.Key, ["name"] = names[p.Key], ["by"] = p.Value.By, ["why"] = p.Value.Why })];
        var nowhere = Of(p => p.Group is null && p.Decided);
        var undecided = Of(p => !p.Decided);
        var decided = result.Places.Count - undecided.Count;
        return new JsonObject
        {
            ["counts"] = new JsonObject
            {
                ["behaviours"] = result.Places.Count, ["bySentence"] = result.Places.Values.Count(p => p.By == Sentence), ["byCode"] = result.Places.Values.Count(p => p.By == Code),
                ["byAi"] = result.Places.Values.Count(p => p.By == Ai), ["byPerson"] = result.Places.Values.Count(p => p.By == Person), ["undecided"] = undecided.Count,
            },
            ["groups"] = new JsonArray([.. result.Groups.Select(g => (JsonNode)new JsonObject
            {
                ["id"] = g.Id, ["title"] = g.Title, ["inFsd"] = g.Section is not null, ["screen"] = g.Screen, ["menu"] = g.Menu, ["behaviours"] = Of(p => p.Group?.Id == g.Id),
            })]),
            ["nowhere"] = nowhere, ["undecided"] = undecided,
            // D762: each ruling on code no section covers, with its feature; null when it has none.
            ["rulings"] = new JsonArray([.. result.Rulings.OrderBy(r => r.Key, O).Select(r => (JsonNode)new JsonObject { ["ruling"] = r.Key, ["group"] = r.Value.Group?.Id, ["why"] = r.Value.Why })]),
            ["summary"] = $"{decided} of {result.Places.Count} behaviours have their place, in {result.Groups.Count} features ({result.Groups.Count(g => g.Section is null)} the FSD has no section for); {undecided.Count} undecided.",
        };
    }

    [GeneratedRegex(@"^(?:(?<doc>\S+)\s+)?(?<id>S-\d+)$")]
    private static partial Regex SectionRx();

    [GeneratedRegex(@"^  (?<id>[A-Za-z0-9_.\-]+):\s+(?:'(?<q>(?:[^']|'')+)'|(?<p>[^'#]+?))\s*(?:#.*)?$")]
    private static partial Regex AnswerRx();
}
