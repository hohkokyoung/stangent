using System.Text.Json.Nodes;
using Stangent.Spec.Fsd;
using Stangent.Spec.Tests;

namespace Stangent.Spec.Groups;

/// <summary>
/// D762 (5): what a PM's ruling means for the tests of a behaviour, said from the moment of the ruling; the tests themselves change with
/// the app's code, never before, since until then the app still does what they check. Worked out from the rulings and the test map
/// each time, never saved (D7).
/// </summary>
public static class TestMarks
{
    /// <summary>Ruled out of the app: its tests go when it does.</summary>
    public const string Remove = "remove";
    /// <summary>Ruled to work differently: its tests get the new expected result with the app's change.</summary>
    public const string Update = "update";

    /// <param name="Expect">What the app should do: the FSD's sentence, or the PM's. Null for <see cref="Remove"/>.</param>
    /// <param name="OfFeature">The whole feature the ruling was on, by its title; null for a ruling on this behaviour itself.</param>
    /// <param name="Tests">The test classes that run only behaviours ruled the same way.</param>
    /// <param name="Shared">Those that also run other behaviours: to be looked at, never simply taken out.</param>
    /// <param name="CodeChanged">The app's code behind it changed since the ruling was saved: time to look whether its tests did too.</param>
    public sealed record Mark(string Kind, string? Expect, string? OfFeature, IReadOnlyList<string> Tests, IReadOnlyList<string> Shared, bool CodeChanged)
    {
        /// <summary>The ruling it comes from, in words.</summary>
        public string Why => Kind == Remove ? $"The PM ruled {(OfFeature is null ? "this" : $"“{OfFeature}”")} out of the app." : $"The PM ruled that the app should do this instead: “{Expect}”";

        /// <summary>The mark in two or three words.</summary>
        public string Word => (Kind, Tests.Count, Shared.Count) switch
        {
            (Remove, > 0, _) => "Tests to be removed", (Remove, 0, 0) => "No tests to remove", (_, 0, 0) => "Needs a test",
            (_, 0, _) => "Tests to check", _ => "Tests need updating",
        };

        /// <summary>What happens to its tests, in words.</summary>
        public string Todo
        {
            get
            {
                static string N(int n) => n == 1 ? "1 test" : $"{n} tests";
                var own = Tests.Count == 0 && Shared.Count == 0 ? (Kind == Remove ? "No test runs it, so none has to go." : "No test runs it yet: one is needed with the change.")
                    : (Tests.Count == 0 ? "" : $"{N(Tests.Count)} to {(Kind == Remove ? "take out" : "update")} when the app changes.")
                      + (Shared.Count == 0 ? "" : $"{(Tests.Count == 0 ? "" : " ")}{N(Shared.Count)} also {(Shared.Count == 1 ? "runs" : "run")} other things, so {(Shared.Count == 1 ? "it stays" : "they stay")}: check what {(Shared.Count == 1 ? "it expects" : "they expect")} of this.");
                return own + (CodeChanged ? " The app's code here has changed since: see that its tests did too." : "");
            }
        }

        public string Said => $"{Why} {Todo}";

        public JsonObject ToJson() => new()
        {
            ["kind"] = Kind, ["word"] = Word, ["why"] = Why, ["todo"] = Todo, ["expect"] = Expect, ["feature"] = OfFeature, ["codeChanged"] = CodeChanged,
            ["tests"] = new JsonArray([.. Tests.Select(t => (JsonNode)t)]), ["shared"] = new JsonArray([.. Shared.Select(t => (JsonNode)t)]),
        };
    }

    /// <summary>The marked behaviours, by id. A behaviour's own ruling wins over its feature's; one that needs another look marks nothing.</summary>
    public static IReadOnlyDictionary<string, Mark> Build(string root, TestPages.TestMap map, BehaviourGroups.Result groups)
    {
        var O = StringComparer.Ordinal;
        var byFlow = map.Rulings.Where(r => r.LinkKind == "flow" && r.KeyLink?.StartsWith(OwnRulings.Feature, StringComparison.Ordinal) != true).ToLookup(r => r.LinkId, O);
        var byFeature = map.Rulings.Where(r => r.KeyLink?.StartsWith(OwnRulings.Feature, StringComparison.Ordinal) == true).ToLookup(r => r.KeyLink![OwnRulings.Feature.Length..], O);
        var found = new Dictionary<string, (string Kind, TestPages.RulingRow By, string? Feature)>(O);
        foreach (var (id, place) in groups.Places)
        {
            var own = byFlow[id].Where(r => r.Ruling is not null && r.Standing is not ("flagged" or "not-found" or "blank")).ToList();
            if (own.Select(r => (Kind: KindOf(r), Row: r)).FirstOrDefault(x => x.Kind is not null) is { Kind: { } kind } hit) found[id] = (kind, hit.Row, null);
            else if (own.All(r => r.State is not "undocumented") && place.Group is { Section: null } g && byFeature[g.Id].FirstOrDefault(r => r.Standing == "ruled" && r.Ruling == "remove") is { } all)
                found[id] = (Remove, all, g.Title);
        }
        if (found.Count == 0) return new Dictionary<string, Mark>(O);

        var flows = map.Areas.SelectMany(a => a.Flows).Where(f => !f.IsShared).ToList();
        static IEnumerable<string> ClassesOf(TestPages.FlowRow f) => f.Paths.SelectMany(p => p.Runs.Concat(p.Checks)).Distinct(StringComparer.Ordinal);
        var runs = flows.SelectMany(f => ClassesOf(f).Select(c => (Class: c, f.Id))).ToLookup(x => x.Class, x => x.Id, O);
        var since = Changed(root, found.Values.Select(v => v.By).DistinctBy(r => r.Key));
        var marks = new Dictionary<string, Mark>(O);
        foreach (var f in flows.Where(f => found.ContainsKey(f.Id)))
        {
            var (kind, by, feature) = found[f.Id];
            var changed = since.GetValueOrDefault(by.Key);
            // A rule in the PM's own words, written into the FSD since: nothing else says when the app caught up, so its code changing does.
            if (by.State == "match" && changed) continue;
            // Never "take it out" of a test that runs anything still wanted; the same test for two behaviours ruled out together may go.
            var alone = ClassesOf(f).ToLookup(c => runs[c].All(id => found.TryGetValue(id, out var o) && o.Kind == kind && (kind == Remove || id == f.Id)));
            marks[f.Id] = new Mark(kind, kind == Remove ? null : by.Statement ?? by.Quote, feature, [.. alone[true].Order(O)], [.. alone[false].Order(O)], changed);
        }
        return marks;
    }

    static string? KindOf(TestPages.RulingRow r) => (r.State, r.Ruling) switch
    {
        ("undocumented", "remove") => Remove,
        ("gap" or "conflict", "fsd-right" or "restated") => Update,
        ("match", "confirmed") when r.Became == "restated" => Update,
        _ => null,
    };

    /// <summary>Whether git shows the app's code behind each ruling changed since the commit that saved it; a draft's hasn't.</summary>
    static Dictionary<string, bool> Changed(string root, IEnumerable<TestPages.RulingRow> rulings)
    {
        var result = new Dictionary<string, bool>(StringComparer.Ordinal);
        var check = new TruthMap.CodeCheck(root, root);
        foreach (var doc in rulings.GroupBy(r => r.Doc))
        {
            if (Rulings.Load(root, doc.Key).File is not { } file) continue;
            var blame = TruthMap.Blame(root, Rulings.PathFor(root, doc.Key));
            var keys = doc.Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var (section, e) in file.WithSections)
            {
                var key = TestPages.RulingKey(doc.Key, new JsonObject { ["section"] = e.KeySection, ["quote"] = e.KeyQuote, ["link"] = e.KeyLink, ["page"] = e.KeyPage });
                if (keys.Contains(key)) result[key] = check.Since(TruthMap.Who(e, section, blame)?.Commit, e.Evidence, e.Link) == "changed";
            }
        }
        return result;
    }
}
