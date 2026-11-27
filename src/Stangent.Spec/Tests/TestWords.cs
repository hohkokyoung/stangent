using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Graph;
using Stangent.Spec.Fsd;
using Stangent.Spec.Pages;

namespace Stangent.Spec.Tests;

/// <summary>
/// Phase 5 layer 5 (D507, D508), the paid part: the behaviours of the chosen areas in business words and their edge cases.
/// D60's three parts: <c>tests words</c> prepares each flow's picks and open kinds (<see cref="TestCases"/>),
/// <c>stangent-case-writer</c> writes one line per pick and at most one case per open kind, <c>tests words-check</c> checks
/// them by code (D416's line check; a case only for an open kind, citing that kind's fact, one per kind). One retry; then a
/// failing line keeps the code's label and a failing case is dropped and counted (D111). Kept in <c>specs/tests/words.json</c>
/// (AI output, D18), reused while a flow hashes the same.
/// </summary>
public static class TestWords
{
    public const string Contract = "test-words";
    public const int Version = 2;
    public const string Schema = "test-words.v2.json";
    public const string OutputSchema = "tests-words-output.v2.json";
    public const string Writer = "stangent-case-writer";
    public const double DefaultUsd = 2.0;
    /// <summary>D513 (6): the writer reads the code, so it needs turns for its reads.</summary>
    public const int MaxTurns = 40;
    public const string Case = "case", HandledAnswer = "handled", NoneAnswer = "none";
    const string InputFile = "input.md";
    const string OutputFile = "output.json";
    static readonly StringComparer O = StringComparer.Ordinal;

    public static string WordsPath(string root) => Path.Combine(root, TestPages.Folder, "words.json");
    public static string RunDir(string root) => Path.Combine(root, ".stangent", "tests", "words");
    static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    /// <summary>One cited line: where, and the text quoted from it.</summary>
    public sealed record Looked(string At, string Quote);

    /// <summary>D512 (2): the writer's checked answer for one open kind: a case, handled or none, with the lines it read.</summary>
    public sealed record Answer(int Kind, string Said, string Text, string? Why, IReadOnlyList<Looked> Lines);

    /// <summary>A flow's checked words: its lines by item id, the items that failed twice, its answers per open kind, and how many
    /// answers were dropped (refused twice or never given).</summary>
    public sealed record Worded(IReadOnlyDictionary<string, string> Lines, IReadOnlySet<string> Failed, IReadOnlyList<Answer> Answers, int Dropped)
    {
        /// <summary>The proposals the PM answers: kinds answered <c>case</c>.</summary>
        public IReadOnlyList<Answer> Cases => [.. Answers.Where(a => a.Said == Case)];
        public Answer? Of(int kind) => Answers.FirstOrDefault(a => a.Kind == kind);
    }

    /// <summary><c>words.json</c>'s <c>flows</c>, or an empty object; a file of an older version holds nothing reusable (D513).</summary>
    public static JsonObject Load(string root) =>
        PageRun.LoadJson(WordsPath(root)) is JsonObject o && (int?)o["version"] == Version ? o["flows"] as JsonObject ?? [] : [];

    /// <summary>A flow's words, only when they were checked against these very picks and kinds.</summary>
    public static Worded? For(JsonObject words, TestCases.Picks p)
    {
        if (words[p.Flow] is not JsonObject w || (string?)w["itemsHash"] != p.Hash) return null;
        var lines = (w["lines"] as JsonObject ?? []).Where(kv => kv.Value is JsonValue).ToDictionary(kv => kv.Key, kv => (string)kv.Value!, O);
        var failed = (w["failed"] as JsonArray ?? []).Select(x => (string)x!).ToHashSet(O);
        var answers = (w["answers"] as JsonArray ?? []).OfType<JsonObject>().Select(ReadAnswer).ToList();
        return new Worded(lines, failed, answers, (int?)w["dropped"] ?? 0);
    }

    /// <summary>D508 (4): the areas a run covers: those ranked critical or important, and those named by number.</summary>
    public static List<TestPages.AreaRow> Chosen(TestPages.TestMap map, IReadOnlyCollection<int> named)
    {
        foreach (var n in named.Where(n => map.Areas.All(a => a.N != n)))
            throw new StangentException("bad_area", $"There's no area {n}: the index lists 1 to {map.Areas.Count}.", ExitCodes.Usage);
        return [.. map.Areas.Where(a => named.Contains(a.N) || map.CallOf(a) is TestPages.Critical or TestPages.Important)];
    }

    static Answer ReadAnswer(JsonObject c) => new((int)c["kind"]!, (string)c["answer"]!, (string)c["text"]!, (string?)c["why"],
        [.. (c["looked"] as JsonArray ?? []).OfType<JsonObject>().Select(l => new Looked((string)l["at"]!, (string)l["quote"]!))]);

    static JsonObject WriteAnswer(Answer a)
    {
        var o = new JsonObject { ["kind"] = a.Kind, ["answer"] = a.Said, ["text"] = a.Text };
        if (a.Why is { Length: > 0 } why) o["why"] = why;
        o["looked"] = new JsonArray([.. a.Lines.Select(l => (JsonNode)new JsonObject { ["at"] = l.At, ["quote"] = l.Quote })]);
        return o;
    }

    // ---- tests words: prepare ----------------------------------------------------------------------------------------------

    /// <summary><c>tests words --map &lt;id&gt; [--area n]… [--max-cost N|none]</c>: the chosen areas' behaviours whose picks have no
    /// checked words yet, prepared for the writer. Without a cost choice they are counted and the command named (rule 9).</summary>
    public static (JsonObject Result, RunStep? Step) Run(StangentRepo repo, string? mapId, IReadOnlyCollection<int> areas, string? maxCost)
    {
        var root = repo.Root;
        double? cap = maxCost switch
        {
            null => null,
            "none" => DefaultUsd,
            var v when double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0 => d,
            _ => throw new StangentException("usage", "--max-cost takes a dollar figure (1.5) or `none`.", ExitCodes.Usage),
        };
        var map = TestPages.Load(root);
        TestPages.CheckMapId(map, mapId);
        var chosen = Chosen(map, areas);
        if (chosen.Count == 0)
            throw new StangentException("no_areas", "No area is ranked critical or important and none was named: rank areas first (`/stangent:tests`), or name them with --area <n>.", ExitCodes.Usage);
        var words = Load(root);
        var picks = chosen.SelectMany(a => a.Flows).Select(f => TestCases.For(root, f, map.IsShared)).OfType<TestCases.Picks>().ToList();
        var waiting = picks.Where(p => For(words, p) is null).ToList();
        var result = new JsonObject
        {
            ["map"] = map.MapId, ["areas"] = new JsonArray([.. chosen.Select(a => (JsonNode)$"{a.N} {a.Name}")]),
            ["behaviours"] = picks.Count, ["worded"] = picks.Count - waiting.Count, ["waiting"] = waiting.Count,
            ["openKinds"] = waiting.Sum(p => p.OpenGates.Count()),
            ["flows"] = new JsonArray([.. waiting.Select(p => (JsonNode)p.Flow)]),
        };
        if (TestCases.GraphNote(root) is { } note) result["graph"] = note;
        if (waiting.Count == 0)
        {
            result["summary"] = $"{picks.Count} behaviour{(picks.Count == 1 ? " is" : "s are")} in plain words already; nothing to word.";
            return (result, null);
        }
        var areaArgs = string.Join(" ", areas.Order().Select(n => $"--area {n}"));
        if (cap is null)
        {
            result["summary"] = $"{waiting.Count} of {picks.Count} behaviours in {chosen.Count} area{(chosen.Count == 1 ? "" : "s")} wait for business words and edge cases, which an AI writes (paid, rule 9).";
            result["next"] = $"Choose a cost cap: `plugin/scripts/tests-words-run.sh --max-cost 1 --map {map.MapId}{(areaArgs.Length > 0 ? " " + areaArgs : "")}` (or `--max-cost none` for the writer's own ${DefaultUsd.ToString(CultureInfo.InvariantCulture)}).";
            return (result, null);
        }
        var step = Prepare(repo, map.MapId, waiting, cap.Value, maxCost == "none");
        result["summary"] = $"{waiting.Count} of {picks.Count} behaviours prepared for the writer ({result["openKinds"]} open edge-case kinds).";
        return (result, step);
    }

    /// <summary>The writer's input for one flow: its items, then the kinds it may propose with their facts.</summary>
    public static string Input(string id, string name, TestCases.Picks p)
    {
        var sb = new StringBuilder($"## {id} · {name}\n\n");
        foreach (var i in p.Items)
        {
            sb.Append($"- **{i.Id}** ({i.Kind}): `{i.Code.Replace("`", "'", StringComparison.Ordinal)}`");
            if (i.Conditions.Count > 0) sb.Append($" — {string.Join("; ", i.Conditions)}");
            sb.Append('\n');
        }
        var open = p.OpenGates.ToList();
        sb.Append(open.Count == 0 ? "\nEdge-case kinds to answer: none (each kind is impossible here or already handled).\n\n" : "\nEdge-case kinds to answer (each one: case, handled or none, with the lines you read):\n\n");
        foreach (var g in open)
        {
            sb.Append($"- **E{g.Kind}** {TestCases.KindNames[g.Kind]}:\n");
            foreach (var f in g.Facts) sb.Append($"  - **{f.Id}**: {f.Text.Replace("`", "'", StringComparison.Ordinal)}\n");
        }
        if (open.Count > 0) sb.Append('\n');
        return sb.ToString();
    }

    static RunStep Prepare(StangentRepo repo, string mapId, List<TestCases.Picks> flows, double cap, bool none)
    {
        var root = repo.Root;
        var dir = RunDir(root);
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        Directory.CreateDirectory(dir);
        var map = TestPages.Load(root);
        var names = map.Areas.SelectMany(a => a.Flows).ToDictionary(f => f.Id, f => f.Name, O);
        var sb = new StringBuilder("# Instructions\n\n").Append(Bundles.Instructions("tests-words-writer.md")).Append("\n# The flows\n\n");
        var list = new JsonArray();
        var k = 0;
        foreach (var p in flows)
        {
            var id = $"T{++k}";
            list.Add(new JsonObject { ["id"] = id, ["flow"] = p.Flow, ["hash"] = p.Hash });
            sb.Append(Input(id, names.GetValueOrDefault(p.Flow, p.Flow), p));
        }
        sb.Append("# Output schema\n\n```json\n").Append(SchemaRegistry.EmbeddedText(OutputSchema).TrimEnd('\n')).Append("\n```\n");
        File.WriteAllText(Path.Combine(dir, InputFile), sb.ToString());
        var state = new JsonObject
        {
            ["map"] = mapId, ["commit"] = Git.Head(root), ["capUsd"] = cap, ["capChosen"] = none ? "none" : "usd",
            ["flows"] = list, ["retryUsed"] = false, ["usage"] = Usage.None.ToJson(),
        };
        MoveStage(root, state, "prepared", $"{flows.Count} behaviours to word");
        Save(dir, state);
        return Next(root, dir, "prepared");
    }

    static RunStep Next(string root, string dir, string status) => new(status, "words", Writer,
        $"Input: {Rel(root, Path.Combine(dir, InputFile))}\nWrite your JSON to: {Rel(root, Path.Combine(dir, OutputFile))}",
        Rel(root, Path.Combine(dir, OutputFile)), Schema: OutputSchema);

    static void MoveStage(string root, JsonObject state, string to, string reason) =>
        StateChanges.Apply(root, state, StateKinds.TestsWordsRun, "tests/words", to, StateActor.Code("stangent tests words"), reason);

    static void Save(string dir, JsonObject state) => Quotes.WriteAtomic(Path.Combine(dir, "state.json"), CanonicalJson.Serialize(state));

    /// <summary>D512 (2), D513 (6): the writer's limits: read-only search of the repo, never stangent's folder or git's, its turns,
    /// what is left of the cap. Paths absolute (D89): <c>//repo/x</c>.</summary>
    public static JsonObject DriverLimits(StangentRepo repo)
    {
        var root = AbsoluteRule(repo.Root);
        var state = PageRun.LoadJson(Path.Combine(RunDir(repo.Root), "state.json")) as JsonObject;
        var cap = (double?)state?["capUsd"] ?? DefaultUsd;
        var spent = state is null ? 0 : Usage.FromJson(state["usage"]).CostUsd;
        return new JsonObject
        {
            ["root"] = root,
            ["tools"] = "Read,Grep,Glob",
            ["allowedTools"] = new JsonArray($"Read({root}/**)"),
            ["disallowedTools"] = new JsonArray($"Read({root}/.stangent/**)", $"Read({root}/.git/**)"),
            ["permissionMode"] = "dontAsk", ["maxTurns"] = MaxTurns,
            ["maxBudgetUsd"] = Math.Round(Math.Max(cap - spent, 0.01), 4),
        };
    }

    /// <summary><c>/repo/x</c> → <c>//repo/x</c>; <c>C:\repo\x</c> → <c>//c/repo/x</c> (Claude Code's absolute rule paths).</summary>
    static string AbsoluteRule(string path)
    {
        var p = Path.GetFullPath(path).Replace('\\', '/').TrimEnd('/');
        if (p.Length >= 2 && p[1] == ':') p = "/" + char.ToLowerInvariant(p[0]) + p[2..];
        return "/" + p;
    }

    // ---- tests words-check -------------------------------------------------------------------------------------------------

    sealed record Checked(Dictionary<string, string> Lines, HashSet<string> Failed, List<Answer> Answers, int Refused);

    /// <summary><c>tests words-check</c>: each flow's answer checked by code against its picks; passing words kept in
    /// <c>words.json</c> and the pages rewritten. One retry for the flows with problems.</summary>
    public static (JsonObject Result, RunStep Step) Check(StangentRepo repo, Usage? usage)
    {
        var root = repo.Root;
        var dir = RunDir(root);
        var state = PageRun.LoadJson(Path.Combine(dir, "state.json")) as JsonObject
            ?? throw new StangentException("not_prepared", "No words run: run `stangent tests words --map <id> --max-cost <usd>` first.", ExitCodes.Usage);
        var stage = (string?)state["stage"];
        if (stage is "checked" or "failed") return (new JsonObject { ["run"] = stage }, new RunStep("current", "none"));
        var outPath = Path.Combine(dir, OutputFile);
        if (stage == "retry" && usage is null && !File.Exists(outPath))
            throw new StangentException("no_output", $"The retry has no answer yet ({Rel(root, outPath)}). Run the writer with the retry's prompt, or pass --usage for a call that returned nothing.", ExitCodes.Usage);
        state["usage"] = Usage.FromJson(state["usage"]).Add(usage ?? Usage.None).ToJson();

        var errors = new List<string>();
        var output = PageChecks.Parse(File.Exists(outPath) ? File.ReadAllText(outPath) : "", errors) as JsonObject;
        if (errors.Count == 0 && output is null) errors.Add("The output isn't a JSON object.");
        if (errors.Count == 0) errors.AddRange(SchemaRegistry.Embedded.ValidateDeep(OutputSchema, output!.ToJsonString()).Select(e => $"Schema: {e}"));
        if (output is null && (!File.Exists(outPath) || new FileInfo(outPath).Length == 0))
            errors.Insert(0, "You returned no answer (most likely you ran out of turns or budget). This time, answer with every flow.");

        var map = TestPages.Load(root);
        var rows = map.Areas.SelectMany(a => a.Flows).ToDictionary(f => f.Id, O);
        var asked = (state["flows"] as JsonArray ?? []).OfType<JsonObject>()
            .Select(f => (Id: (string)f["id"]!, Pick: rows.TryGetValue((string)f["flow"]!, out var r) ? TestCases.For(root, r, map.IsShared) : null, Hash: (string)f["hash"]!, Flow: (string)f["flow"]!))
            .ToList();
        var answers = errors.Count == 0 ? output!["flows"]!.AsArray().OfType<JsonObject>().ToList() : [];
        var problems = new List<string>(errors);
        // D513 (2)–(3): the cited lines are read from the working tree, each file once; the way from the flow files and the graph.
        var cache = new Dictionary<string, string[]?>(O);
        string[]? ReadLines(string rel) => cache.TryGetValue(rel, out var c) ? c
            : cache[rel] = File.Exists(Path.Combine(root, rel)) ? File.ReadAllText(Path.Combine(root, rel)).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n') : null;
        var graphPath = GraphStore.PathFor(repo);
        var way = new TestCases.Way(root, answers.Count > 0 && File.Exists(graphPath) ? GraphStore.Load(graphPath) : null);
        var results = new Dictionary<string, Checked>(O);
        var seen = new HashSet<string>(O);
        foreach (var a in answers)
        {
            var id = (string)a["flow"]!;
            var ask = asked.FirstOrDefault(x => x.Id == id);
            if (ask.Id is null) { problems.Add($"{id}: no flow {id} was asked for"); continue; }
            if (!seen.Add(id)) { problems.Add($"{id}: two answers for {id}; give one"); continue; }
            if (ask.Pick is not { } p || p.Hash != ask.Hash) { problems.Add($"{id}: its flow changed since the run was prepared; it is left unworded"); continue; }
            var (c, why) = CheckFlow(p, a, ReadLines, way.Files(rows[ask.Flow].File));
            results[id] = c;
            problems.AddRange(why.Select(w => $"{id}: {w}"));
        }
        foreach (var x in asked.Where(x => !seen.Contains(x.Id))) problems.Add($"{x.Id}: no answer was given for it");

        var retrying = problems.Count > 0 && (bool?)state["retryUsed"] != true;
        var kept = Store(root, asked.Select(x => (x.Id, x.Pick, x.Hash)).ToList(), results, final: !retrying);
        if (kept.Count > 0) Refresh(root);
        if (retrying)
        {
            state["retryUsed"] = true;
            var redo = asked.Where(x => !results.TryGetValue(x.Id, out var r) || r.Failed.Count > 0 || r.Refused > 0)
                .Select(x => (JsonNode)new JsonObject { ["id"] = x.Id, ["flow"] = x.Flow, ["hash"] = x.Hash }).ToList();
            state["flows"] = new JsonArray([.. redo]);
            MoveStage(root, state, "retry", "the code check failed");
            Save(dir, state);
            var sb = new StringBuilder("# The code check failed\n\nAnswer again for these flows only (the others are kept), fixing every problem below; after one more check, a line that still fails keeps the code's own label and a case that still fails is dropped:\n\n");
            foreach (var e in problems.Take(80)) sb.Append($"- {e}\n");
            File.WriteAllText(Path.Combine(dir, "feedback.md"), sb.ToString());
            var previous = Path.Combine(dir, "previous-" + OutputFile);
            if (File.Exists(outPath)) File.Move(outPath, previous, overwrite: true); else File.WriteAllText(previous, "(no output)");
            var next = Next(root, dir, "retry");
            return (Report(root, kept, problems, "retry"), next with { Errors = problems, Prompt = next.Prompt + $"\nYour previous attempt: {Rel(root, previous)}\nWhat to fix: {Rel(root, Path.Combine(dir, "feedback.md"))}" });
        }
        MoveStage(root, state, "checked", problems.Count > 0 ? $"checked, {problems.Count} problems left" : "checked");
        Save(dir, state);
        return (Report(root, kept, problems, "checked"), new RunStep("checked", "none", Errors: problems.Count > 0 ? problems : null));
    }

    /// <summary>The pages follow the words kept; an <c>answers.yaml</c> naming what's gone stops only the pages, never the words.</summary>
    static void Refresh(string root)
    {
        try { TestPages.Write(root); }
        catch (StangentException) { /* `tests map` says why when run */ }
    }

    /// <summary>One flow's answer against its picks and kinds (D508 (1), (3)) and its answers' cited lines (D512 (3), D513 (2)).</summary>
    static (Checked Result, List<string> Why) CheckFlow(TestCases.Picks p, JsonObject a, Func<string, string[]?> read, IReadOnlySet<string> wayFiles)
    {
        var why = new List<string>();
        var lines = new Dictionary<string, string>(O);
        var failed = new HashSet<string>(O);
        var byId = p.Items.ToDictionary(i => i.Id, O);
        foreach (var l in a["lines"]!.AsArray().OfType<JsonObject>())
        {
            var id = (string)l["item"]!;
            var text = ((string)l["text"]!).Trim();
            if (!byId.TryGetValue(id, out var item)) { why.Add($"line for {id}: there is no item {id} (the items are {string.Join(", ", byId.Keys)})"); continue; }
            if (lines.ContainsKey(id) || failed.Contains(id)) { why.Add($"{id}: two lines; give one"); failed.Add(id); lines.Remove(id); continue; }
            if (FlowWords.LineProblem(text, item.Words) is { } wp) { why.Add($"{id}: {wp}"); failed.Add(id); continue; }
            lines[id] = text;
        }
        foreach (var i in p.Items.Where(i => !lines.ContainsKey(i.Id) && !failed.Contains(i.Id))) { why.Add($"{i.Id}: no line was given for it"); failed.Add(i.Id); }

        var kept = new List<Answer>();
        var refused = 0;
        var kinds = new HashSet<int>();
        var context = string.Join(" ", p.Items.Select(i => i.Words));
        foreach (var c in (a["answers"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var kind = int.Parse(((string)c["kind"]!)[1..], CultureInfo.InvariantCulture);
            var answer = new Answer(kind, (string)c["answer"]!, ((string)c["text"]!).Trim(), (string?)c["why"],
                [.. (c["looked"] as JsonArray ?? []).OfType<JsonObject>().Select(l => new Looked(((string)l["at"]!).Trim(), (string)l["quote"]!))]);
            var gate = p.Gates.First(g => g.Kind == kind);
            string? problem = gate.State switch
            {
                TestCases.Handled => $"E{kind}: the code already closes this kind here ({string.Join(", ", gate.By)}); answer only the kinds listed",
                TestCases.Impossible => $"E{kind}: this flow doesn't make it possible ({gate.Why}); answer only the kinds listed",
                _ => null,
            };
            problem ??= !kinds.Add(kind) ? $"E{kind}: two answers for one kind; give one" : null;
            problem ??= LookedProblem(kind, answer, read, wayFiles);
            var quotes = string.Join(" ", answer.Lines.Select(l => l.Quote));
            problem ??= FlowWords.LineProblem(answer.Text, context + " " + string.Join(" ", gate.Facts.Select(f => f.Text)) + " " + quotes) is { } lp ? $"E{kind}: {lp}" : null;
            problem ??= answer.Said == Case && string.IsNullOrWhiteSpace(answer.Why) ? $"E{kind}: a case needs `why`: what is missing, in one sentence" : null;
            if (problem is not null) { why.Add(problem); refused++; continue; }
            kept.Add(answer with { Text = answer.Text.Trim(), Why = answer.Said == Case ? answer.Why?.Trim() : null });
        }
        foreach (var g in p.OpenGates.Where(g => !kinds.Contains(g.Kind)))
        {
            why.Add($"E{g.Kind}: no answer was given; answer every listed kind: case, handled or none, with the lines you read");
            refused++;
        }
        return (new Checked(lines, failed, kept, refused), why);
    }

    /// <summary>D513 (2): each cited line exists and holds its quote within two lines; a case or handled cites a line on the flow's
    /// way; a case is refused when a line it looked at is a guard code knows for its kind.</summary>
    internal static string? LookedProblem(int kind, Answer answer, Func<string, string[]?> read, IReadOnlySet<string> wayFiles)
    {
        foreach (var l in answer.Lines)
            if (TestCases.CiteProblem(l.At, l.Quote, read) is { } cp) return $"E{kind}: `{l.At}`: {cp}";
        if (answer.Said != NoneAnswer && !answer.Lines.Any(l => TestCases.SplitAt(l.At) is { } at && wayFiles.Contains(at.File)))
            return $"E{kind}: none of its lines is on this flow's way ({string.Join(", ", answer.Lines.Select(l => l.At))}); cite a line of the code this flow runs (its files: {string.Join(", ", wayFiles.Order(O).Take(8))}{(wayFiles.Count > 8 ? ", …" : "")})";
        if (answer.Said == Case)
            foreach (var l in answer.Lines)
                if (TestCases.LineAt(l.At, read) is { } line && TestCases.IsKnownGuard(kind, line))
                    return $"E{kind}: `{l.At}` (`{line.Trim()}`) is a guard against this kind, so it isn't unhandled: answer handled if it covers this flow, or explain the case with lines it doesn't cover";
        return null;
    }

    /// <summary>Merges checked words into <c>words.json</c>: a whole answer now; on the last check a flow with failing lines keeps
    /// its passing ones (the rest marked failed) and its refused cases are counted as dropped. Returns the flows kept.</summary>
    static JsonArray Store(string root, List<(string Id, TestCases.Picks? Pick, string Hash)> asked, Dictionary<string, Checked> results, bool final)
    {
        var path = WordsPath(root);
        var file = PageRun.LoadJson(path) is JsonObject old && (int?)old["version"] == Version ? old
            : new JsonObject { ["contract"] = Contract, ["version"] = Version, ["flows"] = new JsonObject() };
        var flows = file["flows"] as JsonObject ?? [];
        file["flows"] = flows;
        var kept = new JsonArray();
        foreach (var (id, pick, hash) in asked)
        {
            if (pick is null || !results.TryGetValue(id, out var r)) continue;
            var whole = r.Failed.Count == 0 && r.Refused == 0;
            if (!whole && !final) continue;   // asked again on the retry
            flows[pick.Flow] = new JsonObject
            {
                ["itemsHash"] = hash,
                ["lines"] = new JsonObject([.. r.Lines.OrderBy(kv => kv.Key, O).Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))]),
                ["failed"] = new JsonArray([.. r.Failed.Order(O).Select(f => (JsonNode)f)]),
                ["answers"] = new JsonArray([.. r.Answers.OrderBy(c => c.Kind).Select(c => (JsonNode)WriteAnswer(c))]),
                ["dropped"] = r.Refused,
            };
            kept.Add((JsonNode)pick.Flow);
        }
        if (kept.Count == 0) return kept;
        var errors = SchemaRegistry.Embedded.Validate(Schema, file.ToJsonString());
        if (errors.Count > 0) throw new StangentException("bad_test_words", $"words.json doesn't match its contract: {errors[0]}");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Quotes.WriteAtomic(path, CanonicalJson.Serialize(file));
        return kept;
    }

    static JsonObject Report(string root, JsonArray kept, List<string> problems, string stage) => new()
    {
        ["run"] = stage, ["worded"] = kept, ["words"] = Rel(root, WordsPath(root)),
        ["problems"] = new JsonArray([.. problems.Select(p => (JsonNode)p)]),
        ["summary"] = $"{kept.Count} behaviour{(kept.Count == 1 ? "" : "s")} in business words" + (stage == "retry" ? ", the rest back to the writer once" : problems.Count > 0 ? $", {problems.Count} problems left (those lines keep the code's labels, those cases dropped)" : ""),
        ["next"] = $"Read the area pages under {TestPages.Folder}/, then commit {Rel(root, WordsPath(root))} with them: the words are AI output, kept (D18).",
    };
}
