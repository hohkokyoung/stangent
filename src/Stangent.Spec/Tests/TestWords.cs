using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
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
/// (AI output, D18), reused while a flow hashes the same. D634: beside the six kinds the writer may propose up to
/// <see cref="MaxFree"/> cases of its own per flow (<c>X1</c>, <c>X2</c>, …), line-checked by code, refused when one reads as one of
/// the six, each approved by the PM; their numbers are never reused on a flow.
/// </summary>
public static partial class TestWords
{
    public const string Contract = "test-words";
    public const int Version = 4;
    public const string Schema = "test-words.v4.json";
    public const string OutputSchema = "tests-words-output.v4.json";
    /// <summary>D741, D742: a risk's weight.</summary>
    public const string Serious = "serious", Minor = "minor";
    /// <summary>D717: a behaviour's short name: about five words, never more than these.</summary>
    const int MaxNameWords = 8, MaxNameChars = 60;
    /// <summary>D634 (2): the writer's own cases kept per flow; the rest dropped and counted.</summary>
    public const int MaxFree = 3;
    const int MaxFreeName = 80;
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
    /// <param name="Weight">D741, D742: serious or minor for a <c>case</c>, as the writer gave it (null before version 4).</param>
    public sealed record Answer(int Kind, string Said, string Text, string? Why, IReadOnlyList<Looked> Lines, string? Weight = null, string? WeightWhy = null);

    /// <summary>D634 (2): one of the writer's own cases on a flow: its permanent number (<c>X1</c>), a short name in its own words,
    /// what could go wrong, why it looks unhandled, the lines it read; <see cref="Stale"/> when a line it cited no longer holds its
    /// quote after the flow changed (D634 (5)).</summary>
    public sealed record Free(int N, string Name, string Text, string Why, IReadOnlyList<Looked> Lines, bool Stale = false, string? Weight = null, string? WeightWhy = null)
    {
        public string Tag => $"X{N}";
    }

    /// <summary>A flow's checked words: its lines by item id, the items that failed twice, its answers per open kind, how many
    /// answers were dropped (refused twice, never given, or past <see cref="MaxFree"/>), the writer's own cases, and whether they
    /// were written with D634's own cases asked for (a version 2 entry wasn't, so <c>tests words</c> asks for it again).</summary>
    /// <param name="Name">D717: the behaviour's short name, when the writer gave one that passed.</param>
    /// <param name="Weighed">D741: worded with weights asked for (version 4); an entry without is worded again.</param>
    public sealed record Worded(IReadOnlyDictionary<string, string> Lines, IReadOnlySet<string> Failed, IReadOnlyList<Answer> Answers, int Dropped,
        IReadOnlyList<Free> Own, bool AskedOwn, string? Name = null, bool Weighed = false)
    {
        /// <summary>The proposals the PM answers: kinds answered <c>case</c>.</summary>
        public IReadOnlyList<Answer> Cases => [.. Answers.Where(a => a.Said == Case)];
        public Answer? Of(int kind) => Answers.FirstOrDefault(a => a.Kind == kind);
    }

    /// <summary><c>words.json</c>'s <c>flows</c>, or an empty object; a version 1 file holds nothing reusable (D513), a version 2
    /// file is read as it is, with no cases of the writer's own (D634).</summary>
    public static JsonObject Load(string root) =>
        PageRun.LoadJson(WordsPath(root)) is JsonObject o && (int?)o["version"] is 2 or 3 or Version ? o["flows"] as JsonObject ?? [] : [];

    /// <summary>A flow's words, only when they were checked against these very picks and kinds.</summary>
    public static Worded? For(JsonObject words, TestCases.Picks p)
    {
        if (words[p.Flow] is not JsonObject w || (string?)w["itemsHash"] != p.Hash) return null;
        var lines = (w["lines"] as JsonObject ?? []).Where(kv => kv.Value is JsonValue).ToDictionary(kv => kv.Key, kv => (string)kv.Value!, O);
        var failed = (w["failed"] as JsonArray ?? []).Select(x => (string)x!).ToHashSet(O);
        var answers = (w["answers"] as JsonArray ?? []).OfType<JsonObject>().Select(ReadAnswer).ToList();
        return new Worded(lines, failed, answers, (int?)w["dropped"] ?? 0, OwnOf(w), w["freeNext"] is not null, (string?)w["name"], (bool?)w["weighed"] == true);
    }

    /// <summary>The writer's own cases an entry holds, whatever its hash.</summary>
    static List<Free> OwnOf(JsonObject w) => [.. (w["free"] as JsonArray ?? []).OfType<JsonObject>().Select(c => new Free(
        (int)c["n"]!, (string)c["name"]!, (string)c["text"]!, (string)c["why"]!,
        [.. (c["looked"] as JsonArray ?? []).OfType<JsonObject>().Select(l => new Looked((string)l["at"]!, (string)l["quote"]!))],
        (bool?)c["stale"] ?? false, (string?)c["weight"], (string?)c["weightWhy"]))];

    /// <summary>D634 (5): the writer's own cases on a flow the PM has answered, from its last entry whatever its hash: kept when the
    /// flow is worded again, and never proposed twice.</summary>
    public static List<Free> Answered(JsonObject words, string flow, IReadOnlyDictionary<string, TestPages.Given> calls) =>
        words[flow] is JsonObject w ? [.. OwnOf(w).Where(c => calls.ContainsKey(TestPages.OwnKey(flow, c.N)))] : [];

    static JsonObject WriteFree(Free c)
    {
        var o = new JsonObject
        {
            ["n"] = c.N, ["name"] = c.Name, ["text"] = c.Text, ["why"] = c.Why,
            ["looked"] = new JsonArray([.. c.Lines.Select(l => (JsonNode)new JsonObject { ["at"] = l.At, ["quote"] = l.Quote })]),
        };
        if (c.Stale) o["stale"] = true;
        if (c.Weight is { } wt) { o["weight"] = wt; o["weightWhy"] = c.WeightWhy; }
        return o;
    }

    /// <summary>D508 (4): the areas a run covers: those ranked critical or important, and those named by number. D743, for
    /// <c>tests words</c> only (<paramref name="suggested"/>): also an area the PM hasn't ranked whose suggestion (D709) is
    /// critical or important, when no area is named (D752); one the PM ranked not needed stays out. D757: each area comes back
    /// with only the behaviours whose own rank counts (their own, their FSD section's, then the area's), so ranking a section
    /// never pays for the whole part of the app it touches; an area named with <c>--area</c> comes whole. D759: sections named
    /// with <c>--section</c> come alone, whatever is ranked or suggested. D768: ranks and suggestions go by feature; only what has none
    /// goes by its part of the app.</summary>
    public static List<TestPages.AreaRow> Chosen(TestPages.TestMap map, IReadOnlyCollection<int> named, bool suggested = false, IReadOnlyCollection<TestPages.SectionRow>? sections = null)
    {
        if (sections is { Count: > 0 })
            return [.. map.Areas.Select(a => a with { Flows = [.. a.Flows.Where(f => sections.Any(s => map.Covers(s, f)))] }).Where(a => a.Flows.Count > 0)];
        foreach (var n in named.Where(n => map.Areas.All(a => a.N != n)))
            throw new StangentException("bad_area", $"There's no area {n}: the index lists 1 to {map.Areas.Count}.", ExitCodes.Usage);
        // D752: code's suggestions fill in only when no area is named, so `--area 7` words area 7 (and the ranked ones) alone,
        // and a big app can be worded one area at a time.
        suggested = suggested && named.Count == 0;
        var chosen = new List<TestPages.AreaRow>();
        // D768: code's suggestion for each feature as a whole, wherever its behaviours sit in the app.
        string Suggested(TestPages.AreaRow of) => TestPages.Suggest(map, of, TestPages.Coverage(TestPages.Counted(map, of.Flows.SelectMany(f => f.Paths)))) is { } s ? (string)s["call"]! : "";
        var byFeature = !suggested ? [] : map.Areas.SelectMany(a => a.Flows).Where(f => !f.IsShared && map.FeatureOf(f) is not null).GroupBy(f => map.FeatureOf(f)!.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => Suggested(new TestPages.AreaRow(0, g.Key, "", [.. g])), StringComparer.Ordinal);
        foreach (var a in map.Areas)
        {
            if (named.Contains(a.N)) { chosen.Add(a); continue; }
            var fallback = suggested && map.CallOf(a).Length == 0 ? Suggested(a with { Flows = [.. a.Flows.Where(f => f.IsShared || map.FeatureOf(f) is null)] }) : "";
            string Fallback(TestPages.FlowRow f) => suggested && !f.IsShared && map.FeatureOf(f) is { } g ? byFeature[g.Id] : fallback;
            var flows = a.Flows.Where(f => (map.CallOf(a, f) is { Length: > 0 } c ? c : Fallback(f)) is TestPages.Critical or TestPages.Important).ToList();
            if (flows.Count > 0) chosen.Add(a with { Flows = flows });
        }
        return chosen;
    }

    /// <summary>D759: the sections <c>--section</c> names, each once. Not with <c>--area</c>: an area brings the ranked ones along, a
    /// section comes alone, so the two together would say nothing clear about what is paid for.</summary>
    public static List<TestPages.SectionRow> NamedSections(TestPages.TestMap map, IReadOnlyCollection<int> areas, IReadOnlyCollection<string>? named)
    {
        if (named is not { Count: > 0 }) return [];
        if (areas.Count > 0) throw new StangentException("usage", "Give --section or --area, not both: a section comes alone, an area comes with what is ranked.", ExitCodes.Usage);
        return [.. named.Select(n => TestPages.NamedSection(map, n)).DistinctBy(s => s.Key)];
    }

    static Answer ReadAnswer(JsonObject c) => new((int)c["kind"]!, (string)c["answer"]!, (string)c["text"]!, (string?)c["why"],
        [.. (c["looked"] as JsonArray ?? []).OfType<JsonObject>().Select(l => new Looked((string)l["at"]!, (string)l["quote"]!))],
        (string?)c["weight"], (string?)c["weightWhy"]);

    static JsonObject WriteAnswer(Answer a)
    {
        var o = new JsonObject { ["kind"] = a.Kind, ["answer"] = a.Said, ["text"] = a.Text };
        if (a.Why is { Length: > 0 } why) o["why"] = why;
        o["looked"] = new JsonArray([.. a.Lines.Select(l => (JsonNode)new JsonObject { ["at"] = l.At, ["quote"] = l.Quote })]);
        if (a.Weight is { } wt) { o["weight"] = wt; o["weightWhy"] = a.WeightWhy; }
        return o;
    }

    /// <summary>
    /// D742: a case's weight as shown: the PM's own (<paramref name="pm"/>) wins; else E3 and E4 (another user's data, a role
    /// that shouldn't get in) are serious by code's rule, whatever the writer said; else the writer's. Null when none is known
    /// (worded before version 4). <c>By</c> is <c>pm</c>, <c>code</c> or <c>ai</c>.
    /// </summary>
    public static (string Weight, string? Why, string By)? WeightOf(int kind, string? aiWeight, string? aiWhy, string? pm)
    {
        if (pm is Serious or Minor) return (pm, null, "pm");
        if (kind is 3 or 4) return (Serious, AccessWhy, "code");
        return aiWeight is Serious or Minor ? (aiWeight, aiWhy, "ai") : null;
    }

    /// <summary>D742: the reason code gives when it makes an access case serious.</summary>
    public const string AccessWhy = "It lets someone past an access rule.";

    /// <summary>D741: a case's or own case's weight checked: one of the two, with a plain reason (D416's line check).</summary>
    internal static string? WeightProblem(string label, string? weight, string? why, string context) =>
        weight is not (Serious or Minor) ? $"{label}: it needs `weight`: serious or minor"
        : string.IsNullOrWhiteSpace(why) ? $"{label}: it needs `weightWhy`: why it is {weight}, in one plain sentence"
        : FlowWords.LineProblem(why.Trim(), context) is { } p ? $"{label}: `weightWhy`: {p}" : null;

    /// <summary>D717: a behaviour's short name checked: present, about five words, no code names, and not its B line cut off.</summary>
    internal static string? NameProblem(string? name, string? sentence, string context)
    {
        if (string.IsNullOrWhiteSpace(name)) return "it needs `name`: the behaviour in about five plain words";
        name = name.Trim();
        var words = WordRx().Matches(name.ToLowerInvariant()).Count;
        if (words > MaxNameWords || name.Length > MaxNameChars)
            return $"the name is {words} words ({name.Length} characters); keep it to about five words, at most {MaxNameWords}";
        if (FlowWords.LineProblem(name, context) is { } p) return $"the name: {p}";
        if (sentence is not null)
        {
            var (n, b) = (NameKey(name), NameKey(sentence));
            if (b.Length > n.Length && b.StartsWith(n + " ", StringComparison.Ordinal))
                return "the name is its B line cut off; name the behaviour in a few words of its own";
        }
        return null;
    }

    // ---- tests words: prepare ----------------------------------------------------------------------------------------------

    /// <summary><c>tests words --map &lt;id&gt; [--area n]… [--section id]… [--max-cost N|none]</c>: the chosen areas' behaviours whose picks have no
    /// checked words yet, prepared for the writer. Without a cost choice they are counted and the command named (rule 9).</summary>
    public static (JsonObject Result, RunStep? Step) Run(StangentRepo repo, string? mapId, IReadOnlyCollection<int> areas, string? maxCost, IReadOnlyCollection<string>? sections = null)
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
        var named = NamedSections(map, areas, sections);
        var chosen = Chosen(map, areas, suggested: true, named);
        if (chosen.Count == 0)
            throw new StangentException("no_areas", "Nothing is ranked or suggested critical or important and no area was named: rank FSD sections or areas first (`/stangent:tests`), or name some with --section <id> or --area <n>.", ExitCodes.Usage);
        var words = Load(root);
        var picks = chosen.SelectMany(a => a.Flows).Select(f => TestCases.For(root, f, map.IsShared)).OfType<TestCases.Picks>().ToList();
        // D634: an entry written before the writer's own cases were asked for is worded again, so it gets them; D741: so is
        // one written before weights and short names were (version 3), so its cases get a weight.
        var waiting = picks.Where(p => For(words, p) is not { AskedOwn: true, Weighed: true }).ToList();
        var result = new JsonObject
        {
            ["map"] = map.MapId, ["areas"] = new JsonArray([.. chosen.Select(a => (JsonNode)$"{a.N} {a.Name}")]),
            ["behaviours"] = picks.Count, ["worded"] = picks.Count - waiting.Count, ["waiting"] = waiting.Count,
            ["openKinds"] = waiting.Sum(p => p.OpenGates.Count()),
            ["flows"] = new JsonArray([.. waiting.Select(p => (JsonNode)p.Flow)]),
        };
        if (named.Count > 0) result["sections"] = new JsonArray([.. named.Select(s => (JsonNode)s.Label)]);
        var where = named.Count > 0 ? string.Join(", ", named.Select(s => s.Label)) : $"{chosen.Count} area{(chosen.Count == 1 ? "" : "s")}";
        if (TestCases.GraphNote(root) is { } note) result["graph"] = note;
        if (waiting.Count == 0)
        {
            result["summary"] = $"{picks.Count} behaviour{(picks.Count == 1 ? " is" : "s are")} in plain words already; nothing to word.";
            return (result, null);
        }
        if (cap is null)
        {
            result["summary"] = $"{waiting.Count} of {picks.Count} behaviours in {where} wait for business words and edge cases, which an AI writes (paid, rule 9).";
            result["next"] = $"Choose a cost cap: `plugin/scripts/tests-words-run.sh --max-cost 1 --map {map.MapId}{TestPages.ChoiceArgs(map, areas, named)}` (or `--max-cost none` for the writer's own ${DefaultUsd.ToString(CultureInfo.InvariantCulture)}).";
            return (result, null);
        }
        var step = Prepare(repo, map.MapId, waiting, cap.Value, maxCost == "none");
        result["summary"] = $"{waiting.Count} of {picks.Count} behaviours prepared for the writer ({result["openKinds"]} open edge-case kinds).";
        return (result, step);
    }

    /// <summary>A flow's picked items, one line each: id, kind, its code line, its conditions.</summary>
    internal static string Items(IEnumerable<TestCases.Item> items)
    {
        var sb = new StringBuilder();
        foreach (var i in items)
        {
            sb.Append($"- **{i.Id}** ({i.Kind}): `{i.Code.Replace("`", "'", StringComparison.Ordinal)}`");
            if (i.Conditions.Count > 0) sb.Append($" — {string.Join("; ", i.Conditions)}");
            sb.Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>The writer's input for one flow: its items, the kinds it may propose with their facts, then its own cases the PM
    /// already answered (D634 (5): kept, never proposed again).</summary>
    public static string Input(string id, string name, TestCases.Picks p, IReadOnlyList<Free>? answered = null)
    {
        var sb = new StringBuilder($"## {id} · {name}\n\n");
        // G.2 (D688): the items are the app's own lines, fenced as data.
        sb.Append(Untrusted.Wrap($"the app's code, flow {name}", Items(p.Items)));
        var open = p.OpenGates.ToList();
        sb.Append(open.Count == 0 ? "\nEdge-case kinds to answer: none (each kind is impossible here or already handled).\n\n" : "\nEdge-case kinds to answer (each one: case, handled or none, with the lines you read):\n\n");
        foreach (var g in open)
        {
            sb.Append($"- **E{g.Kind}** {TestCases.KindNames[g.Kind]}:\n");
            foreach (var f in g.Facts) sb.Append($"  - **{f.Id}**: {f.Text.Replace("`", "'", StringComparison.Ordinal)}\n");
        }
        if (open.Count > 0) sb.Append('\n');
        sb.Append(answered is { Count: > 0 }
            ? $"Your own cases (up to {MaxFree}, or none). Already proposed here and answered, kept, never propose again: {string.Join("; ", answered.Select(c => $"{c.Tag} {c.Name}"))}.\n\n"
            : $"Your own cases (up to {MaxFree}, or none): none proposed here yet.\n\n");
        return sb.ToString();
    }

    static RunStep Prepare(StangentRepo repo, string mapId, List<TestCases.Picks> flows, double cap, bool none)
    {
        var root = repo.Root;
        var dir = RunDir(root);
        Stangent.Core.RunShelf.Clear(dir);   // AU.2: an earlier run is kept under .stangent/runs/
        Directory.CreateDirectory(dir);
        var map = TestPages.Load(root);
        var names = map.Areas.SelectMany(a => a.Flows).ToDictionary(f => f.Id, f => f.Name, O);
        var words = Load(root);
        var sb = new StringBuilder("# Instructions\n\n").Append(Bundles.Instructions("tests-words-writer.md")).Append("\n# The flows\n\n");
        var list = new JsonArray();
        var k = 0;
        foreach (var p in flows)
        {
            var id = $"T{++k}";
            list.Add(new JsonObject { ["id"] = id, ["flow"] = p.Flow, ["hash"] = p.Hash });
            sb.Append(Input(id, names.GetValueOrDefault(p.Flow, p.Flow), p, Answered(words, p.Flow, map.CaseCalls)));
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
            ["maxBudgetUsd"] = Usage.Budget(cap - spent),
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

    /// <summary>A flow's answer after the check: its lines, the items failing, the answers and own cases kept (unnumbered), how many
    /// were refused (sent back once) and how many own cases came past <see cref="MaxFree"/> (dropped, never sent back).</summary>
    sealed record Checked(Dictionary<string, string> Lines, HashSet<string> Failed, List<Answer> Answers, List<Free> Own, int Refused, int Over, string? Name = null);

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
        var words = Load(root);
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
            var (c, why) = CheckFlow(p, a, ReadLines, way.Files(rows[ask.Flow].File), Answered(words, ask.Flow, map.CaseCalls));
            results[id] = c;
            problems.AddRange(why.Select(w => $"{id}: {w}"));
        }
        foreach (var x in asked.Where(x => !seen.Contains(x.Id))) problems.Add($"{x.Id}: no answer was given for it");

        var retrying = problems.Count > 0 && (bool?)state["retryUsed"] != true;
        var kept = Store(root, asked.Select(x => (x.Id, x.Pick, x.Hash)).ToList(), results, final: !retrying, map.CaseCalls, ReadLines);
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
    static (Checked Result, List<string> Why) CheckFlow(TestCases.Picks p, JsonObject a, Func<string, string[]?> read, IReadOnlySet<string> wayFiles,
        IReadOnlyList<Free> answered)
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
                [.. (c["looked"] as JsonArray ?? []).OfType<JsonObject>().Select(l => new Looked(((string)l["at"]!).Trim(), (string)l["quote"]!))],
                (string?)c["weight"], ((string?)c["weightWhy"])?.Trim());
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
            // D741, D742: a case says how much it matters; code's own rule for E3 and E4 is applied when shown, not here.
            problem ??= answer.Said == Case ? WeightProblem($"E{kind}", answer.Weight, answer.WeightWhy, context + " " + quotes) : null;
            if (problem is not null) { why.Add(problem); refused++; continue; }
            kept.Add(answer.Said == Case ? answer with { Text = answer.Text.Trim(), Why = answer.Why?.Trim() }
                : answer with { Text = answer.Text.Trim(), Why = null, Weight = null, WeightWhy = null });
        }
        foreach (var g in p.OpenGates.Where(g => !kinds.Contains(g.Kind)))
        {
            why.Add($"E{g.Kind}: no answer was given; answer every listed kind: case, handled or none, with the lines you read");
            refused++;
        }
        var (own, ownRefused, over) = CheckOwn(p, a["free"] as JsonArray ?? [], read, wayFiles, answered, context, why);
        // D717: the short name, checked like a line; one that fails twice is left out and the page keeps code's name.
        var name = ((string?)a["name"])?.Trim();
        if (NameProblem(name, lines.GetValueOrDefault("B"), context) is { } np) { why.Add($"name: {np}"); failed.Add("name"); name = null; }
        return (new Checked(lines, failed, kept, own, refused + ownRefused, over, name), why);
    }

    /// <summary>D634 (3), D635: the writer's own cases, checked as far as code can, in order: the first <see cref="MaxFree"/> that
    /// pass are kept (new ones per wording; answered ones are carried beside them), any after that dropped and counted, never sent
    /// back; each with a short name and a `why`, no code names, every cited line real and holding its quote, one on the flow's way;
    /// refused when its name reads as one of the six kinds, or repeats one of its own on this flow.</summary>
    static (List<Free> Kept, int Refused, int Over) CheckOwn(TestCases.Picks p, JsonArray given, Func<string, string[]?> read,
        IReadOnlySet<string> wayFiles, IReadOnlyList<Free> answered, string context, List<string> why)
    {
        var kept = new List<Free>();
        var refused = 0;
        var names = answered.Select(c => NameKey(c.Name)).ToHashSet(O);
        var all = given.OfType<JsonObject>().ToList();
        var over = 0;
        for (var i = 0; i < all.Count; i++)
        {
            if (kept.Count == MaxFree) { over++; continue; }
            var c = all[i];
            var name = ((string)c["name"]!).Trim();
            var text = ((string)c["text"]!).Trim();
            var because = ((string?)c["why"] ?? "").Trim();
            var looked = (c["looked"] as JsonArray ?? []).OfType<JsonObject>().Select(l => new Looked(((string)l["at"]!).Trim(), (string)l["quote"]!)).ToList();
            var label = $"own case {i + 1} (\"{(name.Length > 40 ? name[..40] + "…" : name)}\")";
            var quotes = string.Join(" ", looked.Select(l => l.Quote));
            string? problem = name.Length > MaxFreeName ? $"{label}: the name is {name.Length} characters; keep it to {MaxFreeName}" : null;
            problem ??= because.Length == 0 ? $"{label}: it needs `why`: what is missing, in one sentence" : null;
            var weight = (string?)c["weight"];
            var weightWhy = ((string?)c["weightWhy"])?.Trim();
            problem ??= WeightProblem(label, weight, weightWhy, context + " " + quotes);
            problem ??= FlowWords.LineProblem(name, context + " " + quotes) is { } np ? $"{label}: the name: {np}" : null;
            problem ??= FlowWords.LineProblem(text, context + " " + quotes) is { } tp ? $"{label}: {tp}" : null;
            problem ??= looked.Select(l => TestCases.CiteProblem(l.At, l.Quote, read) is { } cp ? $"{label}: `{l.At}`: {cp}" : null).FirstOrDefault(x => x is not null);
            problem ??= !looked.Any(l => TestCases.SplitAt(l.At) is { } at && wayFiles.Contains(at.File))
                ? $"{label}: none of its lines is on this flow's way ({string.Join(", ", looked.Select(l => l.At))}); cite a line of the code this flow runs" : null;
            problem ??= SixKindOf(name) is { } k
                ? $"{label}: it reads as E{k}, {TestCases.KindNames[k].ToLowerInvariant()}, one of the six kinds code checks itself; " + (p.Gates.First(g => g.Kind == k).State == TestCases.Open
                    ? $"answer it under E{k}, not as your own" : $"code found E{k} {p.Gates.First(g => g.Kind == k).State} here, so leave it out")
                : null;
            problem ??= !names.Add(NameKey(name)) ? $"{label}: it repeats a case of your own on this flow; give each once, and never one listed as already answered" : null;
            if (problem is not null) { why.Add(problem); refused++; continue; }
            kept.Add(new Free(0, name, text, because, looked, Weight: weight, WeightWhy: weightWhy));
        }
        return (kept, refused, over);
    }

    static string NameKey(string name) => string.Join(' ', WordRx().Matches(name.ToLowerInvariant()).Select(m => m.Value));

    /// <summary>D634 (3), D635: the kind among E1–E6 a case's name says it is, by each kind's plain words, or null. Narrow on
    /// purpose: a project's own case may well mention an admin, a limit or something empty in passing.</summary>
    internal static int? SixKindOf(string words)
    {
        for (var k = 1; k < SixKindRx.Length; k++)
            if (SixKindRx[k]?.IsMatch(words) == true) return k;
        return null;
    }

    static readonly Regex?[] SixKindRx =
    [
        null,
        new(@"\b(?:added|saved|created|stored|listed|booked|charged|paid|refunded|imported) twice\b|\bduplicate (?:entry|entries|row|rows|record|records|item|items)\b|\bsecond copy\b|\btwo copies\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        new(@"\b(?:empty|blank) (?:list|title|name|field|fields|input|form|search|value|text|body|request|query|comment|message)\b|\btoo long (?:a |an )?(?:title|name|text|input|value|comment|message|path|url)\b|\btoo (?:large|big) (?:a |an )?(?:file|upload|input|text|body|request|list)\b|\b(?:no|missing) input\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        new(@"\banother (?:user|person|account|member)(?:'s)?\b|\bsomeone else'?s?\b|\bother (?:users|people)'s?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        new(@"\b(?:without|lacking|missing) (?:the |a |an )?(?:right )?(?:role|admin rights|permission)\b|\bnot an? (?:admin|administrator)\b|\bnon-?admins?\b|\bwrong role\b|\brole (?:that|who) shouldn't\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        new(@"\bno longer exists?\b|\b(?:was|been|already|is) (?:deleted|removed)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        new(@"\bdouble[- ]?(?:click|tap)|\b(?:click|clicks|clicked|clicking|press|pressed|pressing|tap|tapped|tapping|submit|submitted|submitting|send|sent|sending) (?:it |the \w+ )?twice\b|\btwice (?:quickly|fast|in a row)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
    ];

    [GeneratedRegex(@"[a-z0-9]+")]
    private static partial Regex WordRx();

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
    static JsonArray Store(string root, List<(string Id, TestCases.Picks? Pick, string Hash)> asked, Dictionary<string, Checked> results, bool final,
        IReadOnlyDictionary<string, TestPages.Given> calls, Func<string, string[]?> read)
    {
        var path = WordsPath(root);
        // A version 2 or 3 file is carried into version 4 as it is: its entries are valid, with no own cases (D634) or weights
        // and names (D741, D717); they are worded again on the next paid run.
        var file = PageRun.LoadJson(path) is JsonObject old && (int?)old["version"] is 2 or 3 or Version ? old
            : new JsonObject { ["contract"] = Contract, ["flows"] = new JsonObject() };
        file["version"] = Version;
        var flows = file["flows"] as JsonObject ?? [];
        file["flows"] = flows;
        var kept = new JsonArray();
        foreach (var (id, pick, hash) in asked)
        {
            if (pick is null || !results.TryGetValue(id, out var r)) continue;
            var whole = r.Failed.Count == 0 && r.Refused == 0;
            if (!whole && !final) continue;   // asked again on the retry
            // D634 (5): the PM's answered own cases carried, each line checked again (stale when one no longer holds its quote);
            // new ones numbered after every number this flow ever gave, so none is reused.
            var before = flows[pick.Flow] as JsonObject;
            var next = (int?)before?["freeNext"] ?? (before is null ? 1 : OwnOf(before).Select(c => c.N + 1).DefaultIfEmpty(1).Max());
            var own = new List<Free>();
            if (before is not null)
                foreach (var c in OwnOf(before).Where(c => calls.ContainsKey(TestPages.OwnKey(pick.Flow, c.N))))
                    own.Add(c with { Stale = c.Lines.Any(l => TestCases.CiteProblem(l.At, l.Quote, read) is not null) });
            foreach (var c in r.Own) own.Add(c with { N = next++ });
            flows[pick.Flow] = new JsonObject
            {
                ["itemsHash"] = hash,
                ["lines"] = new JsonObject([.. r.Lines.OrderBy(kv => kv.Key, O).Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))]),
                // A short name that failed asks for the retry but is no line: the page counts only lines as kept in code's words.
                ["failed"] = new JsonArray([.. r.Failed.Where(f => f != "name").Order(O).Select(f => (JsonNode)f)]),
                ["weighed"] = true,
                ["answers"] = new JsonArray([.. r.Answers.OrderBy(c => c.Kind).Select(c => (JsonNode)WriteAnswer(c))]),
                ["dropped"] = r.Refused + r.Over,
                ["free"] = new JsonArray([.. own.OrderBy(c => c.N).Select(c => (JsonNode)WriteFree(c))]),
                ["freeNext"] = next,
            };
            if (r.Name is { } shortName) ((JsonObject)flows[pick.Flow]!)["name"] = shortName;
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
