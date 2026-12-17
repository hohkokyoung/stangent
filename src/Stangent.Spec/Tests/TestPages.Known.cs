using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Stangent.Spec.Tests;

/// <summary>D636, D794: the known edge cases: those the PM called critical or important, real problems the app doesn't handle.</summary>
public static partial class TestPages
{
    /// <summary>The project part of a known edge case's own key, as a tracker's: <c>EDGECASE-48213077</c>.</summary>
    public const string EdgeCaseProject = "EDGECASE";

    /// <param name="Key">What names it everywhere, from its behaviour's id, so it stays when the app changes; <paramref name="Number"/> ("7.1 E6") doesn't.</param>
    /// <param name="Rank">How much its behaviour matters.</param>
    /// <param name="Place">The FSD section, feature or part of the app it is in.</param>
    /// <param name="Stale">Its behaviour's code changed since the case was written.</param>
    /// <param name="Saved">The PM's answer is committed as it stands.</param>
    public sealed record KnownCase(string Key, string CaseKey, string Flow, string Number, string Name, string Text, string? Why, string? Note, string Call, string Rank,
        string Behaviour, string Place, bool Stale, bool Saved, IReadOnlyList<TestWords.Looked> Lines);

    public static string EdgeCaseKey(string caseKey) =>
        $"{EdgeCaseProject}-{(10_000_000 + BitConverter.ToUInt32(SHA256.HashData(Encoding.UTF8.GetBytes(caseKey))) % 90_000_000).ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Critical first, then by how much the behaviour matters, then in number order. One whose behaviour changed since stays, marked
    /// stale; one the app now handles, or that is no longer proposed, leaves the list (its answer stays in <c>answers.yaml</c>).</summary>
    public static IReadOnlyList<KnownCase> Known(string root)
    {
        if (!File.Exists(AnswersPath(root)) || !File.ReadAllText(AnswersPath(root)).Contains("\ncases:", StringComparison.Ordinal)) return [];
        var map = Load(root);
        var head = HeadAnswers(root);
        var words = TestWords.Load(root);
        var flows = new Dictionary<string, (AreaRow Area, FlowRow Flow, int At, int Of)>(O);
        foreach (var a in map.Areas)
            for (var i = 0; i < a.Flows.Count; i++) flows[a.Flows[i].Id] = (a, a.Flows[i], a.N, i + 1);
        static int Order(string call) => call switch { Critical => 0, Important => 1, NotNeeded => 3, _ => 2 };
        var found = new List<(KnownCase Case, int At, int Of)>();
        foreach (var (key, given) in map.CaseCalls)
        {
            if (given.Call is not (Critical or Important) || CaseKeyRx().Match(key) is not { Success: true } m || m.Groups["t"].Value != "flow") continue;
            if (!flows.TryGetValue(m.Groups["name"].Value, out var at) || words[at.Flow.Id] is not JsonObject entry) continue;
            var (answers, own, hash, name) = TestWords.Written(entry);
            string tag, title, text;
            string? why;
            IReadOnlyList<TestWords.Looked> lines;
            var stale = TestCases.For(root, at.Flow, map.IsShared)?.Hash != hash;
            if (m.Groups["e"].Success)
            {
                var kind = int.Parse(m.Groups["e"].Value, CultureInfo.InvariantCulture);
                if (answers.FirstOrDefault(x => x.Kind == kind && x.Said == TestWords.Case) is not { } c) continue;
                (tag, title, text, why, lines) = ($"E{kind}", TestCases.KindNames[kind], c.Text, c.Why, c.Lines);
            }
            else
            {
                var n = int.Parse(m.Groups["x"].Value, CultureInfo.InvariantCulture);
                if (own.FirstOrDefault(x => x.N == n) is not { } c) continue;
                (tag, title, text, why, lines) = (c.Tag, c.Name.TrimEnd('.'), c.Text, c.Why, c.Lines);
                stale |= c.Stale;
            }
            var section = map.Sections.FirstOrDefault(s => IsIn(at.Flow, s)) ?? map.Sections.FirstOrDefault(s => map.Covers(s, at.Flow));
            var before = head.Cases.GetValueOrDefault(key);
            found.Add((new KnownCase(EdgeCaseKey(key), key, at.Flow.Id, $"{at.At}.{at.Of} {tag}", title, text, why, given.Note, given.Call, map.CallOf(at.Area, at.Flow),
                name ?? at.Flow.Name, section?.Label ?? map.FeatureOf(at.Flow)?.Label ?? at.Area.Name, stale,
                before?.Call == given.Call && before?.Note == given.Note, lines), at.At, at.Of));
        }
        return [.. found.OrderBy(x => Order(x.Case.Call)).ThenBy(x => Order(x.Case.Rank)).ThenBy(x => x.At).ThenBy(x => x.Of).ThenBy(x => x.Case.Number, O).Select(x => x.Case)];
    }
}
