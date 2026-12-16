using System.Text.Json.Nodes;
using Stangent.Graph;
using Stangent.Spec.Groups;
using Stangent.Spec.Tests;

namespace Stangent.Tickets.Review;

public static partial class PrReview
{
    /// <summary>D540: the pick as <c>tests pick</c> made it (shown, never run: Phase 7 runs it), and each changed path of a ranked
    /// flow by how it's tested. ⚠ for a critical flow's path that is ❌ or runs only; a note for 🟡 read or not measured; ✅
    /// counted; important ones listed plain; not-needed and unranked counted.</summary>
    /// <summary>D762: the behaviours the change itself touches whose tests a PM's ruling marks "to be removed" or "needs updating", and
    /// whether the change edits none of those tests: that is when a test left as it was still checks the old behaviour.</summary>
    static JsonArray Marked(string root, TestPages.TestMap? map, List<Touched> touched, IEnumerable<string> changedFiles)
    {
        var result = new JsonArray();
        if (map is null || map.Rulings.Count == 0) return result;
        var marks = TestMarks.Build(root, map, map.Features);
        // A test class is in the file of its name (`Users.UserTests` in UserTests.cs), or is named by its own file (a spec's path).
        var edited = changedFiles.Select(f => Path.GetFileName(f)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Edited(string cls) => cls.Contains('/', StringComparison.Ordinal) ? edited.Contains(Path.GetFileName(cls))
            : edited.Any(f => f.StartsWith(cls[(cls.LastIndexOf('.') + 1)..] + ".", StringComparison.OrdinalIgnoreCase));
        foreach (var t in touched.Where(t => t.Through is null).DistinctBy(t => t.Flow.Id))
            if (marks.TryGetValue(t.Flow.Id, out var mark))
            {
                var item = mark.ToJson();
                (item["flow"], item["flowId"], item["testsEdited"]) = (t.Flow.Name, t.Flow.Id, mark.Tests.Concat(mark.Shared).Any(Edited));
                result.Add((JsonNode)item);
            }
        return result;
    }

    static JsonObject Tests(JsonObject pick, TestPages.TestMap? map, FlowIndex index, List<Touched> touched, bool unsure)
    {
        var ranks = new Ranks(map, index);
        var warnings = new JsonArray();
        var notes = new JsonArray();
        var important = new JsonArray();
        int tested = 0, notNeeded = 0, unranked = 0;
        foreach (var t in touched)
        {
            // D540: only paths whose own lines the change touches; a start flow reaching it through shared code is listed
            // under `touches`, and the shared flow's own paths carry the ⚠ (it takes the start flows' rank).
            if (t.Through is not null) continue;
            var row = ranks.Row(t.Flow.Id);
            var rank = ranks.Of(t.Flow.Id);
            if (row is null) { if (rank.Length == 0) unranked++; continue; }
            var paths = new List<TestPages.PathRow>();
            if (t.Main && row.Value.Row.Paths.FirstOrDefault(p => p.Main) is { } main) paths.Add(main);
            foreach (var e in t.Exits)
                if (row.Value.Row.Paths.FirstOrDefault(p => !p.Main && !p.Rule && p.Place == e.At) is { } ex) paths.Add(ex);
            foreach (var p in paths)
            {
                var item = new JsonObject
                {
                    ["area"] = ranks.Where(t.Flow.Id), ["flow"] = t.Flow.Name, ["flowId"] = t.Flow.Id, ["path"] = p.Name,
                    ["at"] = p.Main ? t.MainAt : p.Place, ["mark"] = p.Mark, ["rank"] = rank.Length > 0 ? rank : null,
                };
                switch (rank)
                {
                    case TestPages.Critical when p.Mark is "none" or "runs":
                        if (unsure) item["unsure"] = true;
                        warnings.Add(item);
                        break;
                    case TestPages.Critical when p.Mark == "checks":
                        tested++;
                        break;
                    case TestPages.Critical:
                        item["why"] = p.Mark == "read" ? "🟡 read, not proven: a test was read as checking it, never seen failing" : $"not measured: {p.Why ?? "no coverage"}";
                        notes.Add(item);
                        break;
                    case TestPages.Important when p.Mark != "checks":
                        important.Add(item);
                        break;
                    case TestPages.NotNeeded:
                        notNeeded++;
                        break;
                    case "":
                        unranked++;
                        break;
                }
            }
        }
        var suite = (int?)pick["counts"]?["suite"] ?? 0;
        var picked = (int?)pick["counts"]?["picked"] ?? 0;
        return new JsonObject
        {
            ["pick"] = new JsonObject
            {
                ["level"] = pick["level"]?.DeepClone(), ["run"] = pick["run"]?.DeepClone(), ["summary"] = pick["summary"]?.DeepClone(),
                ["rules"] = pick["rules"]?.DeepClone(), ["blindSpots"] = pick["blindSpots"]?.DeepClone(), ["raisedByBlindSpots"] = pick["raisedByBlindSpots"]?.DeepClone(),
                ["counts"] = pick["counts"]?.DeepClone(),
                ["targeted"] = new JsonArray([.. (pick["targeted"] as JsonArray ?? []).Select(c => (JsonNode)(string)c!["class"]!)]),
                ["related"] = new JsonArray([.. (pick["related"] as JsonArray ?? []).Select(c => (JsonNode)(string)c!["class"]!)]),
                // D609: the cases coverage can't speak for (none recorded, or a class it never ran) run in CI too: kept, so
                // "Tests to run" reads what CI runs (TestPick.Runs).
                ["graphTests"] = pick["graphTests"]?.DeepClone() ?? new JsonArray(),
                ["leftOut"] = Math.Max(0, suite - picked),
                ["ran"] = false,
                ["note"] = "shown, not run: Phase 7's CI runs the pick, and the full suite on merge or nightly (D486 (5), D540 (5))",
            },
            ["ranked"] = ranks.Any,
            ["notRanked"] = ranks.Any ? null : "not ranked: no critical behaviours known (the PM ranks areas and flows with `stangent tests answer`)",
            ["unsure"] = unsure,
            ["warnings"] = warnings,
            ["notes"] = notes,
            ["important"] = important,
            ["counts"] = new JsonObject { ["criticalTested"] = tested, ["notNeeded"] = notNeeded, ["unranked"] = unranked },
        };
    }
}
