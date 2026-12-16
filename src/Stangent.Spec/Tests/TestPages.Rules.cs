using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Graph;

namespace Stangent.Spec.Tests;

/// <summary>
/// D773 (the owner: "i mean the individual test, i cant say which one is critical or not"): the PM's priority on one rule of a
/// behaviour: its usual way, a case it handles, a guard, a role rule. Kept in <c>answers.yaml</c> under <c>rules:</c> by the
/// behaviour's id and the code's own words for the rule, never its number on the page, so a rule added above it moves nothing.
/// </summary>
public static partial class TestPages
{
    /// <summary>What the usual way is called in a rule's key: it has no words of its own in the code.</summary>
    const string UsualWay = "the usual way";

    static string RuleName(PathRow p) => p.Main ? UsualWay : p.Rule ? p.Name : p.What ?? p.Name;

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpacesRx();

    static string RuleKey(string flowId, string name) => $"flow:{flowId} rule {SpacesRx().Replace(name, " ").Trim()}";

    /// <summary>A rule as the dashboard names it beside its behaviour's number (<c>7.1 R3f2a91bc</c>): its key hashed, so a page read before the code
    /// changed can never rank another rule.</summary>
    static string RuleTag(string key) => "R" + TestCoverage.Hash(key)[..8];

    /// <summary>The PM's call on the rule a path is part of, or nothing.</summary>
    public static string RuleCall(TestMap map, FlowRow f, PathRow p) => map.RuleCalls.GetValueOrDefault(RuleKey(f.Id, RuleName(p)))?.Call ?? "";

    /// <summary>The most serious call the PM gave one of a behaviour's rules: critical, important, or nothing.</summary>
    public static string MarkedRule(TestMap map, FlowRow f)
    {
        var start = RuleKey(f.Id, "");
        var calls = map.RuleCalls.Where(kv => kv.Key.StartsWith(start, StringComparison.Ordinal)).Select(kv => kv.Value.Call).ToHashSet(O);
        return calls.Contains(Critical) ? Critical : calls.Contains(Important) ? Important : "";
    }

    /// <summary>A behaviour's rules as its opened row lists them, each with its key: the usual way, the cases it handles, its guards, its role rules.</summary>
    static IEnumerable<(string Key, string Label)> RulesOf(TestMap map, FlowRow f, TestCases.Picks p) =>
        new[] { UsualWay }.Select(n => (RuleKey(f.Id, n), n))
            .Concat(p.Items.Where(i => i.Kind == "handled").Select(i => (RuleKey(f.Id, RuleName(p.Paths[i.Id][0])), HandledLabel(i))))
            .Concat(p.Items.Where(i => i.Kind == "guard").Select(i => (GuardKey(f, i), i.Code)))
            .Concat(f.Paths.Where(x => x.Rule && !map.IsShared(x)).Select(x => (RuleKey(f.Id, RuleName(x)), x.Name)))
            .DistinctBy(x => x.Item1);

    static string GuardKey(FlowRow f, TestCases.Item guard) => RuleKey(f.Id, "guard: " + guard.Code);

    /// <summary>The rules marked critical or important that no test run can measure (a guard in the code), with where each is: the test writer says so
    /// rather than leaving them out silently (rule 10).</summary>
    public static IEnumerable<(string Place, string Name, string Call)> MarkedGuards(string root, TestMap map, FlowRow f)
    {
        if (MarkedRule(map, f).Length == 0 || TestCases.For(root, f, map.IsShared) is not { } p) return [];
        return p.Items.Where(i => i.Kind == "guard").Select(i => (i.At, i.Code, Call: map.RuleCalls.GetValueOrDefault(GuardKey(f, i))?.Call ?? "")).Where(x => x.Call is Critical or Important).ToList();
    }

    /// <summary>D773: rules the PM ranked whose words are gone from the code. Listed, never refused: code changes all the time.</summary>
    static List<string> RulesGone(TestMap map, Func<FlowRow, TestCases.Picks?> picks)
    {
        if (map.RuleCalls.Count == 0) return [];
        var there = map.Areas.SelectMany(a => a.Flows).Where(f => map.RuleCalls.Keys.Any(k => k.StartsWith(RuleKey(f.Id, ""), StringComparison.Ordinal)))
            .SelectMany(f => picks(f) is { } p ? RulesOf(map, f, p).Select(r => r.Key) : []).ToHashSet(O);
        return [.. map.RuleCalls.Keys.Where(k => !there.Contains(k)).Order(O)];
    }

    /// <summary><c>tests answer "7.1 R3f2a91bc" critical</c>, as the dashboard sends it.</summary>
    static JsonObject AnswerRule(string root, TestMap map, AreaRow area, Match m, string call, string? note)
    {
        if (!string.IsNullOrWhiteSpace(note))
            throw new StangentException("bad_answer", "--note goes with an edge case's answer (3.7 E6 critical), not a rule's priority.", ExitCodes.Usage);
        var value = RankOf(call);
        var tag = "R" + m.Groups["r"].Value;
        var i = m.Groups["f"].Success ? int.Parse(m.Groups["f"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        if (i < 1 || i > area.Flows.Count) throw new StangentException("bad_answer", $"A rule is one of a behaviour's: area {area.N} ({area.Name}) has flows {area.N}.1 to {area.N}.{area.Flows.Count}.");
        var flow = area.Flows[i - 1];
        var found = TestCases.For(root, flow, map.IsShared) is { } p ? RulesOf(map, flow, p).Where(r => RuleTag(r.Key) == tag).ToList() : [];
        if (found.Count != 1)
            throw new StangentException("bad_answer", $"{area.N}.{i} ({flow.Name}) has no rule {tag} any more: the app's code changed. Reload the page and answer again.");
        var rules = new Dictionary<string, Given>(map.RuleCalls, O);
        if (value == "clear") rules.Remove(found[0].Key); else rules[found[0].Key] = new Given(value, 0);
        WriteAnswers(root, map, rules: rules);
        var what = $"the rule \"{found[0].Label}\" of {area.N}.{i}, {flow.Name}";
        return new JsonObject
        {
            ["answered"] = what, ["call"] = value, ["map"] = map.MapId,
            ["summary"] = value == "clear" ? $"Cleared the call on {what}." : $"{what}: {value.Replace('-', ' ')}.",
        };
    }
}
