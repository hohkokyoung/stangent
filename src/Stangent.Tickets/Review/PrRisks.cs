using System.Globalization;
using System.Text.Json.Nodes;

namespace Stangent.Tickets.Review;

/// <summary>
/// D574 (2), (3): the explainer's risks and the blind second reader's, compared by code by the changed lines they cite, then
/// the "prove it" check's verdicts laid on the ones they disagree on. Code only pairs and sorts; it never judges a risk.
/// </summary>
public static class PrRisks
{
    /// <summary>Two risks name the same thing when one cites a line at most this many lines from a line the other cites, in
    /// the same file: the same few lines of the change (git shows three lines around each change).</summary>
    public const int Near = 3;

    /// <summary>One risk as the two readers named it: by both (paired), or by one; <c>Id</c> (P1, …) when it is disputed.</summary>
    public sealed record Pair(JsonObject? First, JsonObject? Second, string? Id, bool Unread = false)
    {
        public bool Both => First is not null && Second is not null;
        /// <summary>Named by both, rated differently (the owner's pick: any difference is a dispute).</summary>
        public bool RatedApart => Both && (string?)First!["impact"] != (string?)Second!["impact"];
        /// <summary>Sent to the "prove it" check: named by one reader only, rated apart, or (D574's fix attempt, the owner's "Check
        /// agreed 🔴/🟠 too") named by both as data or broken, since two readers of one input can be wrong together; never a
        /// first reader's risk only in files the second reader never reached (<see cref="Unread"/>). Agreed cosmetic ones aren't.</summary>
        public bool Disputed => !Unread && (!Both || RatedApart || (string?)First!["impact"] is "data" or "broken");
    }

    /// <summary>
    /// The two lists paired: each pair the closest cites of the two (an exact shared line first), each risk in one pair at
    /// most; the rest stand alone. In the first reader's order, then the second's own. Disputed ones get P1, P2, ….
    /// <paramref name="side"/> says each cite's side of the diff (<c>R</c> a line the change adds, by its head number; <c>L</c>
    /// one it removes, by its base number): only cites on the same side are compared (fresh check: base 100 isn't near head
    /// 101). <paramref name="unread"/>: files the second reader never reached (the cap, no usable answer).
    /// </summary>
    public static List<Pair> Compare(IReadOnlyList<JsonObject> first, IReadOnlyList<JsonObject> second, Func<string, char>? side = null, IReadOnlySet<string>? unread = null)
    {
        var candidates = new List<(int Distance, int F, int S)>();
        for (var f = 0; f < first.Count; f++)
            for (var s = 0; s < second.Count; s++)
                if (Distance(first[f], second[s], side) is { } d && d <= Near) candidates.Add((d, f, s));
        var partner = new int?[first.Count];
        var taken = new bool[second.Count];
        foreach (var (_, f, s) in candidates.OrderBy(c => c.Distance).ThenBy(c => c.F).ThenBy(c => c.S))
        {
            if (partner[f] is not null || taken[s]) continue;
            partner[f] = s;
            taken[s] = true;
        }
        var pairs = new List<Pair>();
        for (var f = 0; f < first.Count; f++)
            pairs.Add(new Pair(first[f], partner[f] is { } s ? second[s] : null, null,
                partner[f] is null && unread is { Count: > 0 } && Cites(first[f]).Select(Split).OfType<(string File, int Line)>().All(c => unread.Contains(c.File))));
        for (var s = 0; s < second.Count; s++) if (!taken[s]) pairs.Add(new Pair(null, second[s], null));
        var n = 0;
        return [.. pairs.Select(p => p.Disputed ? p with { Id = $"P{++n}" } : p)];
    }

    /// <summary>The fewest lines between a cite of one and a cite of the other in the same file; null when no file is shared.</summary>
    static int? Distance(JsonObject a, JsonObject b, Func<string, char>? side)
    {
        int? best = null;
        foreach (var ca in Cites(a))
            foreach (var cb in Cites(b))
                if (Split(ca) is { } x && Split(cb) is { } y && x.File == y.File && (side is null || side(ca) == side(cb))
                    && Math.Abs(x.Line - y.Line) is var d && (best is null || d < best)) best = d;
        return best;
    }

    static IEnumerable<string> Cites(JsonObject k) => k["cites"]?.AsArray().Select(c => (string?)c).OfType<string>() ?? [];

    static (string File, int Line)? Split(string cite)
    {
        var colon = cite.LastIndexOf(':');
        return colon > 0 && int.TryParse(cite[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var line) ? (cite[..colon], line) : null;
    }

    /// <summary>The disputed risks as the checker gets them: the words and every line either reader cited, never who named it
    /// or how it was rated.</summary>
    public static List<PrExplain.Disputed> Disputed(IEnumerable<Pair> pairs) =>
        [.. pairs.Where(p => p.Id is not null).Select(p => new PrExplain.Disputed(p.Id!, (string)(p.First ?? p.Second)!["text"]!, Union(p)))];

    static List<string> Union(Pair p) => [.. Cites(p.First ?? new JsonObject()).Concat(Cites(p.Second ?? new JsonObject())).Distinct(StringComparer.Ordinal)];

    static int Harm(string? impact) => impact switch { "data" => 3, "broken" => 2, "cosmetic" => 1, _ => 0 };

    /// <summary>
    /// The review's risks once both readers are in: <paramref name="explain"/>'s <c>risks</c> become every pair's risk, each
    /// saying who <c>found</c> it (<c>both</c>, <c>first</c>, <c>second</c>) and, when disputed, its <c>check</c>: confirmed
    /// (the checker's rating), can't tell or not checked (shown unconfirmed, at the higher of two ratings); a risk the checker
    /// proved wrong goes to <c>ruledOut</c> with why. <paramref name="proof"/> is the check's section, null while it hasn't run.
    /// </summary>
    public static void Apply(JsonObject explain, List<Pair> pairs, JsonObject? proof)
    {
        var verdicts = (proof?["verdicts"] as JsonArray ?? []).OfType<JsonObject>().ToDictionary(v => (string)v["risk"]!, StringComparer.Ordinal);
        var risks = new JsonArray();
        var ruledOut = new JsonArray();
        foreach (var p in pairs)
        {
            var risk = (JsonObject)(p.First ?? p.Second)!.DeepClone();
            risk["cites"] = new JsonArray([.. Union(p).Select(c => (JsonNode)c)]);
            risk["found"] = p.Both ? "both" : p.First is not null ? "first" : "second";
            if (p.RatedApart) risk["ratings"] = new JsonArray((string?)p.First!["impact"], (string?)p.Second!["impact"]);
            // Fresh check: two readers' words for one risk may say different things; the second's is kept in the JSON.
            if (p.Both && (string?)p.First!["text"] != (string?)p.Second!["text"]) risk["secondText"] = (string?)p.Second["text"];
            if (p.Unread)
            {
                risk["check"] = "not-checked";
                risk["checkWhy"] = "the second reader didn't reach its file";
            }
            if (p.Id is { } id)
            {
                risk["id"] = id;
                if (p.Both && Harm((string?)p.Second!["impact"]) > Harm((string?)p.First!["impact"])) risk["impact"] = (string?)p.Second["impact"];
                if (verdicts.TryGetValue(id, out var v))
                {
                    risk["checkWhy"] = (string?)v["why"];
                    risk["checkQuotes"] = v["quotes"]?.DeepClone();
                    switch ((string?)v["answer"])
                    {
                        case "wrong":
                            risk["check"] = "wrong";
                            ruledOut.Add(risk);
                            continue;
                        case "confirmed":
                            risk["check"] = "confirmed";
                            risk["impact"] = (string?)v["impact"];
                            break;
                        default:
                            risk["check"] = "cant-tell";
                            break;
                    }
                }
                else
                {
                    risk["check"] = "not-checked";
                    risk["checkWhy"] = proof is null ? "the check didn't run" : (string?)proof["why"] is { } why && (bool?)proof["checked"] != true ? why : "the check gave no verdict that held up";
                }
            }
            risks.Add(risk);
        }
        explain["risks"] = risks;
        explain["ruledOut"] = ruledOut;
    }

    /// <summary>Whether a risk stands without a check (found by both at one rating, or confirmed), or is shown unconfirmed.</summary>
    public static bool Unconfirmed(JsonObject risk) => (string?)risk["check"] is "cant-tell" or "not-checked";
}
