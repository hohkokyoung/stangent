using System.Globalization;
using System.Text.Json.Nodes;
using Stangent.Core;

namespace Stangent.Spec.Tests;

/// <summary>
/// D791: <c>stangent tests map</c>, since the written pages went: checks that every answer still names something the app has, counts, and
/// gives the numbers an answer takes (<c>/stangent:tests</c>); the dashboard shows the same map. Free, no AI.
/// </summary>
public static partial class TestPages
{
    /// <summary>The counts, the features and the parts of the app as <c>tests answer</c> takes them; with <paramref name="of"/> (a section's id, a
    /// feature's name, a part's number) its behaviours and edge cases too. Pages an earlier version wrote are taken away, each named.</summary>
    public static JsonObject Map(string root, string? of = null)
    {
        var map = Load(root);
        var problems = Problems(map);
        if (problems.Count > 0)
            throw new StangentException("answers_stale", $"{Folder}/{AnswersName} names what no longer exists or isn't a call; fix or clear each:", ExitCodes.Failed, problems);
        var words = TestWords.Load(root);
        var flows = map.Areas.SelectMany(a => a.Flows).Where(f => !f.IsShared).ToList();
        // Only what was worded has edge cases.
        var cases = new Dictionary<string, (TestCases.Picks, TestWords.Worded?)>(O);
        foreach (var f in flows.Where(f => words.ContainsKey(f.Id)))
            if (TestCases.For(root, f, map.IsShared) is { } p) cases[f.Id] = (p, TestWords.For(words, p));
        var view = new View(map, Who(root), cases);
        var all = Counted(map, map.Areas.SelectMany(a => a.Flows).SelectMany(f => f.Paths));
        var proposals = map.Areas.SelectMany(a => a.Flows.SelectMany(f => Proposals(view, a, f))).ToList();
        int Count(string mark) => all.Count(p => p.Mark == mark);

        // D768: one rank per feature: an FSD section by its permanent id, then the features the FSD has no section for, by name.
        var features = new JsonArray();
        foreach (var s in map.Sections)
            if (flows.Count(f => map.Covers(s, f)) is > 0 and var n)
                features.Add((JsonNode)Feature(map.Sections.Count(o => o.Id == s.Id) > 1 ? s.Key : s.Id, s.Label, true, map.SectionCalls.GetValueOrDefault(s.Key), n));
        var others = map.Features.Groups.Where(g => g.Section is null && map.Features.In(g.Id).Any()).ToList();
        foreach (var g in others)
            features.Add((JsonNode)Feature(Groups.OwnRulings.Feature + (others.Count(o => string.Equals(o.Title, g.Title, StringComparison.OrdinalIgnoreCase)) > 1 ? g.Label : g.Title),
                g.Label, false, map.FeatureCalls.GetValueOrDefault(g.Id), map.Features.In(g.Id).Count()));
        static JsonObject Feature(string say, string name, bool inFsd, Given? call, int behaviours) =>
            new() { ["say"] = say, ["name"] = name, ["inFsd"] = inFsd, ["call"] = call?.Call, ["behaviours"] = behaviours };

        var ranked = map.SectionCalls.Count + map.FeatureCalls.Count;
        var removed = RemoveOldPages(root);
        var worded = cases.Values.Count(c => c.Item2 is not null);
        var waiting = proposals.Count(p => p.Answer is null);
        var result = new JsonObject
        {
            ["map"] = map.MapId, ["areas"] = map.Areas.Count, ["flows"] = map.Areas.Sum(a => a.Flows.Count), ["paths"] = all.Count,
            ["checks"] = Count("checks"), ["read"] = Count("read"), ["runs"] = Count("runs"), ["none"] = Count("none"), ["unmeasured"] = Count("unmeasured"),
            ["shared"] = map.Shared.Count, ["ranked"] = map.AreaCalls.Count, ["features"] = features.Count, ["featuresRanked"] = ranked,
            ["behaviours"] = flows.Count, ["worded"] = worded, ["cases"] = proposals.Count, ["casesWaiting"] = waiting,
            ["summary"] = $"{Count("checks")} of {all.Count} paths checked by a test{(Count("read") > 0 ? $" ({Count("read")} more read, not proven)" : "")}; {worded} of {flows.Count} behaviours in business words; {waiting} of {proposals.Count} edge cases wait for an answer; {ranked} of {features.Count} features ranked{(map.AreaCalls.Count > 0 ? $", {map.AreaCalls.Count} areas" : "")}."
                + (removed.Count > 0 ? $" Took away {Plural(removed.Count, "written test page")}: the dashboard shows them now (`stangent dashboard`)." : ""),
            ["list"] = features,
            ["parts"] = new JsonArray([.. map.Areas.Select(a => (JsonNode)new JsonObject { ["number"] = a.N, ["name"] = a.Name, ["call"] = map.AreaCalls.GetValueOrDefault(a.Name)?.Call, ["behaviours"] = a.Flows.Count(f => !f.IsShared) })]),
            ["removedPages"] = new JsonArray([.. removed.Select(r => (JsonNode)r)]),
        };
        if (!string.IsNullOrWhiteSpace(of)) result["of"] = Of(view, of.Trim());
        if (TestCases.GraphNote(root) is { } note) result["graph"] = note;
        // D773: a priority whose rule the code no longer has: listed, never dropped or refused.
        if (RulesGone(map, f => TestCases.For(root, f, map.IsShared)) is { Count: > 0 } gone)
        {
            result["rulesGone"] = new JsonArray([.. gone.Select(k => (JsonNode)k)]);
            result["summary"] = (string)result["summary"]! + $" {(gone.Count == 1 ? "1 rule" : $"{gone.Count} rules")} you ranked changed or left the code (`rulesGone`): rank again what matters, then take the old lines out of {AnswersName}.";
        }
        return result;
    }

    /// <summary>One feature's or part's behaviours, each with its number, its call and its edge cases.</summary>
    static JsonObject Of(View view, string named)
    {
        var map = view.Map;
        string name;
        Func<AreaRow, FlowRow, bool> its;
        if (int.TryParse(named, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        {
            var area = map.Areas.FirstOrDefault(a => a.N == n) ?? throw new StangentException("bad_answer", $"There's no area {n}: `tests map` lists 1 to {map.Areas.Count}.");
            (name, its) = (area.Name, (a, _) => a.N == n);
        }
        else if (SectionIdRx().IsMatch(named))
        {
            var section = NamedSection(map, named);
            (name, its) = (section.Label, (_, f) => map.Covers(section, f));
        }
        else
        {
            var feature = FeatureNamed(map, named.StartsWith(Groups.OwnRulings.Feature, StringComparison.Ordinal) ? named[Groups.OwnRulings.Feature.Length..].Trim() : named);
            var ids = map.Features.In(feature.Id).ToHashSet(O);
            (name, its) = (feature.Label, (_, f) => ids.Contains(f.Id));
        }
        var rows = new JsonArray();
        foreach (var a in map.Areas)
            for (var i = 0; i < a.Flows.Count; i++)
            {
                var f = a.Flows[i];
                if (f.IsShared || !its(a, f)) continue;
                var number = $"{a.N}.{i + 1}";
                var call = map.CallOf(a, f);
                rows.Add((JsonNode)new JsonObject
                {
                    ["number"] = number, ["name"] = view.Of(f)?.Words is { } w && w.Lines.TryGetValue("B", out var said) ? said : f.Name,
                    ["tests"] = Coverage(Counted(map, f.Paths)), ["call"] = call.Length > 0 ? call : null, ["ownCall"] = map.FlowCalls.ContainsKey(f.Id),
                    ["cases"] = new JsonArray([.. Proposals(view, a, f).Select(c => (JsonNode)new JsonObject
                    {
                        ["number"] = $"{number} {c.Tag}", ["text"] = $"{c.Name}: {c.Text}", ["call"] = c.Answer?.Call, ["note"] = c.Answer?.Note,
                    })]),
                });
            }
        return new JsonObject { ["name"] = name, ["behaviours"] = rows };
    }

    /// <summary>The pages Stangent wrote until D791, known by their first line: one a person wrote beside them stays.</summary>
    static List<string> RemoveOldPages(string root)
    {
        var removed = new List<string>();
        var dir = Path.Combine(root, Folder);
        var dev = Path.Combine(dir, "dev");
        foreach (var folder in new[] { dir, dev }.Where(Directory.Exists))
            foreach (var path in Directory.GetFiles(folder, "*.md").Order(O))
            {
                if (File.ReadLines(path).FirstOrDefault() != Marker) continue;
                File.Delete(path);
                removed.Add($"{Folder}/{Path.GetRelativePath(dir, path).Replace('\\', '/')}");
            }
        if (Directory.Exists(dev) && !Directory.EnumerateFileSystemEntries(dev).Any()) Directory.Delete(dev);
        return removed;
    }
}
