using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Flows;

namespace Stangent.Core.Tests;

/// <summary>D598: what several flows share is written once, and reading a flow file puts it back exactly.</summary>
public class FlowPiecesTests(ShopGraph shop) : IClassFixture<ShopGraph>, IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-pieces-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void Every_flow_read_back_is_byte_for_byte_the_json_built_and_each_shared_entry_is_written_once()
    {
        var set = FlowBuilder.Build(shop.Graph, shop.Root);
        var files = FlowFiles.Render(set);
        FlowFiles.Write(root, set);
        foreach (var f in set.Flows)
        {
            var rel = $"{FlowFiles.Folder}/{f.Id}.json";
            Assert.Equal(CanonicalJson.Serialize(FlowFiles.Json(f, set)), CanonicalJson.Serialize(FlowFiles.Load(root, rel)!));
            // The file itself holds each step's own numbers and the piece it names, nothing else.
            foreach (var st in JsonNode.Parse(files[rel])!["steps"]!.AsArray().OfType<JsonObject>())
                Assert.Empty(st.Select(p => p.Key).Except(["id", "from", "backTo", "sameAs", FlowFiles.Ref]));   // D602: by id, no `n`
        }
        // Each kind's pieces file holds one entry per different text: fewer than the flows list when any repeats.
        foreach (var (kind, _) in FlowFiles.Shared)
        {
            var pieces = JsonNode.Parse(files[$"{FlowFiles.Pieces}/{kind}.json"])!["pieces"]!.AsObject();
            var refs = set.Flows.SelectMany(f => JsonNode.Parse(files[$"{FlowFiles.Folder}/{f.Id}.json"])![kind]!.AsArray())
                .Select(e => (string)e![FlowFiles.Ref]!).ToList();
            Assert.Equal(refs.Distinct().Order(StringComparer.Ordinal), pieces.Select(p => p.Key).Order(StringComparer.Ordinal));
        }
        Assert.True(set.Flows.Sum(f => f.Steps.Count) > JsonNode.Parse(files[$"{FlowFiles.Pieces}/steps.json"])!["pieces"]!.AsObject().Count);
    }

    [Fact]
    public void A_piece_gone_from_its_file_is_an_error_that_says_so_and_a_file_from_before_v8_reads_as_it_is()
    {
        var set = FlowBuilder.Build(shop.Graph, shop.Root);
        FlowFiles.Write(root, set);
        var flow = set.Flows.First(f => f.Steps.Count > 0);
        var rel = $"{FlowFiles.Folder}/{flow.Id}.json";
        // v7: the whole flow in its own file, no pieces: read unchanged.
        var old = FlowFiles.Json(flow, set);
        File.WriteAllText(Path.Combine(root, $"{FlowFiles.Folder}/old.json"), CanonicalJson.Serialize(old));
        Assert.Equal(CanonicalJson.Serialize(old), CanonicalJson.Serialize(FlowFiles.Load(root, $"{FlowFiles.Folder}/old.json")!));
        // A step's piece missing: never a step silently short of its text.
        var steps = Path.Combine(root, FlowFiles.Pieces, "steps.json");
        var file = JsonNode.Parse(File.ReadAllText(steps))!.AsObject();
        var id = (string)JsonNode.Parse(File.ReadAllText(Path.Combine(root, rel)))!["steps"]![0]![FlowFiles.Ref]!;
        file["pieces"]!.AsObject().Remove(id);
        File.WriteAllText(steps, CanonicalJson.Serialize(file));
        var e = Assert.Throws<StangentException>(() => FlowFiles.Load(root, rel));
        Assert.Equal("flows_piece_missing", e.Code);
        Assert.Contains(id, e.Message, StringComparison.Ordinal);
    }

    /// <summary>With <paramref name="extra"/>, one more step under step 2, put in after A.Test: every later step's number moves up one.</summary>
    static Flow Fanout(string id, string startFile, bool extra = false)
    {
        var f = new Flow
        {
            Id = id, Name = id, Kind = "click",
            Start = new StartInfo($"clicks {id}", new At(startFile, 1, "go()"), "p|start", []),
            Actor = new Actor("user", "a click", null, false),
        };
        // Step 1 is the flow's own call; steps 2–6 are the same code whichever flow calls it, with a loop back inside them.
        f.Steps.Add(new Step { N = 1, What = "calls Service.TestAll", At = new At(startFile, 2, "testAll()"), Kind = "call", Point = "p|testall" });
        f.Steps.Add(new Step { N = 2, From = 1, What = "runs Service.TestAll", At = new At("Service.cs", 10, "TestAll()"), Kind = "call" });
        f.Steps.Add(new Step { N = 3, From = 2, What = "calls A.Test", At = new At("Service.cs", 11, "a.Test()"), Kind = "call", Guessed = true, GuessReason = "one of 2: A.Test, B.Test" });
        var x = extra ? 1 : 0;
        if (extra) f.Steps.Add(new Step { N = 4, From = 2, What = "calls Clock.Now", At = new At("Service.cs", 20, "clock.Now()"), Kind = "call" });
        f.Steps.Add(new Step { N = 4 + x, From = 2, What = "calls B.Test", At = new At("Service.cs", 11, "b.Test()"), Kind = "call", Guessed = true, GuessReason = "one of 2: A.Test, B.Test" });
        f.Steps.Add(new Step { N = 5 + x, From = 4 + x, What = "calls Service.TestAll", At = new At("B.cs", 3, "s.TestAll()"), Kind = "call", BackTo = 2 });
        f.Steps.Add(new Step { N = 6 + x, From = 2, What = "saves Results", At = new At("Service.cs", 12, "db.Save()"), Kind = "database" });
        f.Guesses.Add(new Guess(3, "calls A.Test", "one of 2: A.Test, B.Test"));
        f.Guesses.Add(new Guess(4 + x, "calls B.Test", "one of 2: A.Test, B.Test"));
        f.Guesses.Add(new Guess(1, "calls Service.TestAll", "a value from a hook"));
        f.Links.Add(new Link("continues", "Other.Run", "shared-other", new At("Service.cs", 12, "db.Save()"), "Stops here; Other.Run's own walk continues it", 6 + x, false));
        f.Exits.Add(new Exit("throws", "throws TestFailed", new At("Service.cs", 12, "throw new TestFailed()"), [], 6 + x, "p|testall"));
        return f;
    }

    [Fact]
    public void Steps_the_same_in_two_flows_are_one_linked_part_by_their_ids_and_guesses_with_one_reason_are_one_line()
    {
        var a = Fanout("click-a", "A.tsx");
        var set = new FlowSet("abc1234", new FlowSettings(), [a, Fanout("click-b", "B.tsx")], []);
        var files = FlowFiles.Render(set);
        var part = Assert.Single(files.Keys, k => k.StartsWith($"{FlowFiles.Pieces}/part-", StringComparison.Ordinal));
        var name = Path.GetFileName(part);
        foreach (var id in new[] { "click-a", "click-b" })
        {
            var ids = FlowFiles.StepIds(set.Flows.Single(f => f.Id == id));
            var md = files[$"{FlowFiles.Folder}/{id}.md"];
            // The flow keeps its own step and links to the part for the rest; every step goes by its fixed id (D602).
            Assert.Contains($"- `{ids[1]}` calls Service.TestAll (`", md, StringComparison.Ordinal);
            Assert.Contains($"  - the steps under `{ids[1]}` are the same in other flows, written once in [`{name[..^3]}`](pieces/{name})", md, StringComparison.Ordinal);
            Assert.DoesNotContain("calls A.Test", md, StringComparison.Ordinal);
            Assert.Contains($"- 🟡 step `{ids[1]}`: calls Service.TestAll: a value from a hook", md, StringComparison.Ordinal);
            Assert.Contains($"- **Shared steps:** under `{ids[1]}` in [`{name[..^3]}`](pieces/{name})", md, StringComparison.Ordinal);
            Assert.Contains($"- throws TestFailed, in step `{ids[6]}` (`Service.cs:12`)", md, StringComparison.Ordinal);
        }
        // The steps under the flow's own call have one id in both flows: the point they run in, not where it's called from.
        var s = FlowFiles.StepIds(a);
        Assert.Equal(s.Where(x => x.Key > 1), FlowFiles.StepIds(set.Flows[1]).Where(x => x.Key > 1));
        Assert.NotEqual(s[1], FlowFiles.StepIds(set.Flows[1])[1]);
        var text = files[part];
        Assert.Contains($"- `{s[2]}` runs Service.TestAll (`Service.cs:10`)", text, StringComparison.Ordinal);
        Assert.Contains($"    - `{s[5]}` calls Service.TestAll — goes back to step `{s[2]}` (`B.cs:3`)", text, StringComparison.Ordinal);
        // One reason, two guesses: one line for the reason, a line per step.
        Assert.Contains($"- 🟡 2 guesses, each because: one of 2: A.Test, B.Test\n  - step `{s[3]}`: calls A.Test\n  - step `{s[4]}`: calls B.Test\n", text, StringComparison.Ordinal);
        Assert.Contains($"- step `{s[6]}`: Stops here; Other.Run's own walk continues it → [`shared-other`](../shared-other.md)", text, StringComparison.Ordinal);
        // The JSON is untouched by parts: every step read back.
        FlowFiles.Write(root, set);
        foreach (var f in set.Flows)
            Assert.Equal(CanonicalJson.Serialize(FlowFiles.Json(f, set)), CanonicalJson.Serialize(FlowFiles.Load(root, $"{FlowFiles.Folder}/{f.Id}.json")!));
    }

    [Fact]
    public void Steps_that_go_back_outside_themselves_or_appear_in_one_flow_only_stay_in_the_flow()
    {
        var a = Fanout("click-a", "A.tsx");
        var lone = new FlowSet("abc1234", new FlowSettings(), [a], []);
        Assert.DoesNotContain(FlowFiles.Render(lone).Keys, k => k.Contains("/part-", StringComparison.Ordinal));
        // Step 5 going back to step 1, outside steps 2–6 and a different step in each flow (another file, another id): no part.
        var b = Fanout("click-b", "B.tsx");
        var c = Fanout("click-c", "C.tsx");
        b.Steps[4].BackTo = 1;
        c.Steps[4].BackTo = 1;
        var files = FlowFiles.Render(new FlowSet("abc1234", new FlowSettings(), [b, c], []));
        Assert.DoesNotContain(files.Keys, k => k.Contains("/part-", StringComparison.Ordinal));
        var ids = FlowFiles.StepIds(b);
        Assert.Contains($"      - `{ids[5]}` calls Service.TestAll — goes back to step `{ids[1]}` (`B.cs:3`)", files[$"{FlowFiles.Folder}/click-b.md"], StringComparison.Ordinal);
    }

    /// <summary>The lines of <paramref name="before"/> appear in <paramref name="after"/> in the same order: after only adds lines.</summary>
    static bool OnlyAdds(string before, string after)
    {
        var a = after.Split('\n');
        var i = 0;
        foreach (var line in before.Split('\n'))
        {
            while (i < a.Length && a[i] != line) i++;
            if (i++ >= a.Length) return false;
        }
        return true;
    }

    [Fact]
    public void A_step_put_in_the_middle_adds_its_own_lines_and_changes_no_other_step_in_the_json_or_the_markdown()
    {
        // D602: the trial's PR added a few steps to one method and every later step of each long flow was renumbered.
        var before = FlowFiles.Render(new FlowSet("abc1234", new FlowSettings(), [Fanout("click-a", "A.tsx")], []));
        var after = FlowFiles.Render(new FlowSet("abc1234", new FlowSettings(), [Fanout("click-a", "A.tsx", extra: true)], []));
        foreach (var file in new[] { $"{FlowFiles.Folder}/click-a.json", $"{FlowFiles.Folder}/click-a.md" })
        {
            Assert.True(OnlyAdds(before[file], after[file]), $"{file}:\n{before[file]}\n---\n{after[file]}");
            Assert.True(after[file].Split('\n').Length > before[file].Split('\n').Length, file);
        }
        // Each old step keeps its id; the readers still see numbers, in order, the new step among them.
        var b = FlowFiles.StepIds(Fanout("click-a", "A.tsx"));
        var x = FlowFiles.StepIds(Fanout("click-a", "A.tsx", extra: true));
        Assert.Equal([b[1], b[2], b[3], b[4], b[5], b[6]], [x[1], x[2], x[3], x[5], x[6], x[7]]);
        FlowFiles.Write(root, new FlowSet("abc1234", new FlowSettings(), [Fanout("click-a", "A.tsx", extra: true)], []));
        var read = FlowFiles.Load(root, $"{FlowFiles.Folder}/click-a.json")!;
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], read["steps"]!.AsArray().Select(st => (int)st!["n"]!));
        Assert.Equal(5, (int)read["steps"]![5]!["from"]!);   // "calls Service.TestAll" hangs from B.Test, now step 5
        Assert.Equal(2, (int)read["steps"]![5]!["backTo"]!);
        Assert.Equal(7, (int)read["exits"]![0]!["step"]!);
    }
}
