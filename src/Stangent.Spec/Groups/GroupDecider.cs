using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Flows;
using Stangent.Graph;
using Stangent.Spec.Fsd;
using Stangent.Spec.Pages;
using Stangent.Spec.Tests;

namespace Stangent.Spec.Groups;

/// <summary>
/// D761: the behaviours code couldn't place, decided by an AI, whose answer stands. D60's three parts: <c>groups decide</c>
/// prepares the features and the behaviours (nothing else is read), <c>stangent-grouper</c> answers each once, <c>groups
/// decide-check</c> checks by code that every one has one answer, naming a feature that exists (one of those code narrowed it to)
/// or a new name that isn't one's already. One retry; an answer failing twice leaves its behaviour undecided. Kept in
/// <c>specs/groups-ai.json</c> (D18) and asked again only when the behaviour itself reads differently, so the grouping is the same every run.
/// </summary>
public static class GroupDecider
{
    public const string KeptFile = "specs/groups-ai.json", KeptSchema = "groups-ai.v1.json", OutputSchema = "groups-output.v1.json", Agent = "stangent-grouper";
    public const double DefaultUsd = 1.0;
    const int MaxTurns = 4, MaxName = 60, MaxSteps = 6, MaxExamples = 6, MaxSectionText = 700;
    const string InputFile = "input.md", OutputFile = "output.json";
    static readonly StringComparer O = StringComparer.Ordinal;

    static string RunDir(string root) => Path.Combine(root, ".stangent", "groups", "decide");
    static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    /// <summary>An AI's kept answer: a feature's id, a new one's name, or neither (nowhere).</summary>
    public sealed record Kept(string Hash, string? Group, string? Name, string Why);

    /// <summary>What an AI is shown of a behaviour. Its hash leaves out line numbers, so code moving up or down asks nothing again.</summary>
    public sealed record Asked(string Id, string Name, string Kind, string At, string Code, IReadOnlyList<string> Steps, IReadOnlyList<string> Could)
    {
        public string Hash => TestCoverage.Hash(string.Join('\n', [Kind, Name, At[..(At.LastIndexOf(':') is var c and > 0 ? c : At.Length)], Code, .. Steps, "could", .. Could]))[..16];
    }

    public static IReadOnlyDictionary<string, Kept> Load(string root) =>
        PageRun.LoadJson(Path.Combine(root, KeptFile)) is JsonObject o && (int?)o["version"] == 1
            ? (o["behaviours"] as JsonObject ?? []).Where(kv => kv.Value is JsonObject)
                .ToDictionary(kv => kv.Key, kv => new Kept((string)kv.Value!["hash"]!, (string?)kv.Value["group"], (string?)kv.Value["name"], (string)kv.Value["why"]!), O)
            : new Dictionary<string, Kept>(O);

    /// <summary>What is asked about a behaviour, from its flow file: the same each time while the behaviour is.</summary>
    internal static Asked About(string root, TestPages.FlowRow f, IReadOnlyList<string> could)
    {
        var flow = FlowFiles.Load(root, f.File) ?? [];
        static string Short(string s, int max) => s.Length <= max ? s : s[..max] + "…";
        var steps = (flow["steps"] as JsonArray ?? []).OfType<JsonObject>().Select(s => ((string?)s["what"] ?? "").Trim()).Where(s => s.Length > 0).Distinct(O).Take(MaxSteps).Select(s => Short(s, 160)).ToList();
        return new Asked(f.Id, f.Name, f.FlowKind, (string?)flow["start"]?["at"] ?? "", Short(((string?)flow["start"]?["code"] ?? "").Trim(), 200), steps, could);
    }

    /// <summary>The features as they stand: every FSD section with text of its own, then the app's others, one holding nothing yet included; and what is undecided.</summary>
    static (BehaviourGroups.Result Result, List<BehaviourGroups.Group> Features, List<Asked> Waiting) Read(string root)
    {
        var map = TestPages.Load(root);
        var result = map.Features;
        var flows = map.Areas.SelectMany(a => a.Flows).ToDictionary(f => f.Id, O);
        var features = map.Sections.Where(s => s.HasText).Select(s => new BehaviourGroups.Group(s.Key, s.Label, s)).Concat(result.Others).ToList();
        return (result, features, [.. result.Places.Where(p => !p.Value.Decided).OrderBy(p => p.Key, O).Select(p => About(root, flows[p.Key], p.Value.Could))]);
    }

    /// <summary><c>groups decide [--max-cost N|none]</c>. Without a cost choice the undecided are counted and the command named (rule 9).</summary>
    public static (JsonObject Result, RunStep? Step) Run(StangentRepo repo, string? maxCost)
    {
        var root = repo.Root;
        double? cap = maxCost switch
        {
            null => null,
            "none" => DefaultUsd,
            var v when double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0 => d,
            _ => throw new StangentException("usage", "--max-cost takes a dollar figure (0.5) or `none`.", ExitCodes.Usage),
        };
        var (result, features, waiting) = Read(root);
        var report = new JsonObject { ["behaviours"] = result.Places.Count, ["undecided"] = waiting.Count };
        if (waiting.Count == 0)
        {
            report["summary"] = $"All {result.Places.Count} behaviours have their place already; nothing to ask.";
            return (report, null);
        }
        if (cap is null)
        {
            report["summary"] = $"{waiting.Count} of {result.Places.Count} behaviours are undecided, which an AI decides (paid, rule 9).";
            report["next"] = "Choose a cost cap: `plugin/scripts/groups-run.sh --max-cost 0.5` (or `--max-cost none`).";
            return (report, null);
        }
        AiPolicy.EnsureAllowed(repo.Config, "groups decide");
        var dir = RunDir(root);
        RunShelf.Clear(dir);   // AU.2: an earlier run is kept under .stangent/runs/
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, InputFile), Input(root, result, features, waiting));
        var state = new JsonObject
        {
            ["commit"] = Git.Head(root), ["capUsd"] = cap.Value, ["capChosen"] = maxCost == "none" ? "none" : "usd",
            ["features"] = new JsonArray([.. features.Select(g => (JsonNode)g.Id)]),
            ["behaviours"] = new JsonArray([.. waiting.Select((a, i) => (JsonNode)new JsonObject { ["id"] = $"B{i + 1}", ["flow"] = a.Id, ["hash"] = a.Hash })]),
            ["retryUsed"] = false, ["usage"] = Usage.None.ToJson(),
        };
        Move(root, state, "prepared", $"{waiting.Count} behaviours to place");
        Save(dir, state);
        report["summary"] = $"{waiting.Count} of {result.Places.Count} behaviours prepared for the AI.";
        return (report, Next(root, dir, "prepared"));
    }

    static string Input(string root, BehaviourGroups.Result result, List<BehaviourGroups.Group> groups, List<Asked> waiting)
    {
        var names = TestPages.Load(root).Areas.SelectMany(a => a.Flows).ToDictionary(f => f.Id, f => f.Name, O);
        var sb = new StringBuilder("# Instructions\n\n").Append(Bundles.Instructions("groups-decider.md"));
        // G.2 (D688): the spec's words and the app's own lines are data, fenced.
        var features = new StringBuilder();
        for (var i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            features.Append($"## F{i + 1} · {g.Title}\n");
            features.Append(g.Section is { } s ? $"A section of the spec{(s.Chapter is { } c ? $", in the chapter {c}" : "")}. It says: {(s.Text.Length > MaxSectionText ? s.Text[..MaxSectionText] + "…" : s.Text)}\n"
                : $"Not in the spec. In the app: {(g.Screen is { } w ? w + (g.Menu is { } m ? ", under " + m : "") : g.Part ? "a part of its own" : "named earlier")}.\n");
            var holds = string.Join("; ", result.Places.Where(p => p.Value.Group?.Id == g.Id).OrderBy(p => p.Key, O).Take(MaxExamples).Select(p => names[p.Key]));
            features.Append(holds.Length > 0 ? $"Holds: {holds}\n\n" : "Holds nothing yet.\n\n");
        }
        sb.Append("\n# The features\n\n").Append(Untrusted.Wrap("the app's spec and code, its features", features.ToString()));
        var index = groups.Select((g, i) => (g.Id, N: i + 1)).ToDictionary(x => x.Id, x => x.N, O);
        var asks = new StringBuilder();
        for (var i = 0; i < waiting.Count; i++)
        {
            var a = waiting[i];
            asks.Append($"## B{i + 1} · {a.Name}\n").Append($"- starts: {a.Kind switch { "job" => "by itself, a background job", "screen-opens" => "a page opens", "click" => "a click or a change by the user", var k => k }}\n")
                .Append($"- code: {a.At} `{a.Code.Replace("`", "'", StringComparison.Ordinal)}`\n");
            if (a.Steps.Count > 0) asks.Append($"- does: {string.Join("; ", a.Steps)}\n");
            if (a.Could.Count > 0) asks.Append($"- could only be: {string.Join(" or ", a.Could.Select(c => index.TryGetValue(c, out var n) ? $"F{n}" : c))}\n");
            asks.Append('\n');
        }
        sb.Append("\n# The behaviours to place\n\n").Append(Untrusted.Wrap("the app's code, behaviours", asks.ToString()));
        return sb.Append("\n# Output schema\n\n```json\n").Append(SchemaRegistry.EmbeddedText(OutputSchema).TrimEnd('\n')).Append("\n```\n").ToString();
    }

    static RunStep Next(string root, string dir, string status) => new(status, "decide", Agent,
        $"Input: {Rel(root, Path.Combine(dir, InputFile))}\nWrite your JSON to: {Rel(root, Path.Combine(dir, OutputFile))}",
        Rel(root, Path.Combine(dir, OutputFile)), Schema: OutputSchema);

    static void Move(string root, JsonObject state, string to, string reason) =>
        StateChanges.Apply(root, state, StateKinds.GroupsRun, "groups/decide", to, StateActor.Code("stangent groups decide"), reason);

    static void Save(string dir, JsonObject state) => Quotes.WriteAtomic(Path.Combine(dir, "state.json"), CanonicalJson.Serialize(state));

    /// <summary>No tools (everything judged by is in the prompt), structured output, a few turns, and what is left of the cap.</summary>
    public static JsonObject DriverLimits(StangentRepo repo)
    {
        var state = PageRun.LoadJson(Path.Combine(RunDir(repo.Root), "state.json")) as JsonObject;
        var spent = state is null ? 0 : Usage.FromJson(state["usage"]).CostUsd;
        return new JsonObject { ["tools"] = "", ["permissionMode"] = "dontAsk", ["maxTurns"] = MaxTurns, ["maxBudgetUsd"] = Usage.Budget(((double?)state?["capUsd"] ?? DefaultUsd) - spent) };
    }

    /// <summary><c>groups decide-check</c>: the answers checked, those that pass kept.</summary>
    public static (JsonObject Result, RunStep Step) Check(StangentRepo repo, Usage? usage)
    {
        var root = repo.Root;
        var dir = RunDir(root);
        var state = PageRun.LoadJson(Path.Combine(dir, "state.json")) as JsonObject
            ?? throw new StangentException("not_prepared", "Nothing is prepared: run `stangent groups decide --max-cost <usd>` first.", ExitCodes.Usage);
        var stage = (string?)state["stage"];
        if (stage is "checked" or "failed") return (new JsonObject { ["run"] = stage }, new RunStep("current", "none"));
        var outPath = Path.Combine(dir, OutputFile);
        if (stage == "retry" && usage is null && !File.Exists(outPath))
            throw new StangentException("no_output", $"The retry has no answer yet ({Rel(root, outPath)}).", ExitCodes.Usage);
        state["usage"] = Usage.FromJson(state["usage"]).Add(usage ?? Usage.None).ToJson();

        var problems = new List<string>();
        var output = PageChecks.Parse(File.Exists(outPath) ? File.ReadAllText(outPath) : "", problems) as JsonObject;
        if (problems.Count == 0 && output is null) problems.Add("The output isn't a JSON object.");
        if (problems.Count == 0) problems.AddRange(SchemaRegistry.Embedded.ValidateDeep(OutputSchema, output!.ToJsonString()).Select(e => $"Schema: {e}"));
        var answers = problems.Count == 0 ? output!["answers"]!.AsArray().OfType<JsonObject>().ToList() : [];

        var (result, standing, waiting) = Read(root);
        var now = waiting.ToDictionary(a => a.Id, O);
        var features = state["features"]!.AsArray().Select(x => (string)x!).ToList();
        var byId = standing.ToDictionary(g => g.Id, O);
        var asked = state["behaviours"]!.AsArray().OfType<JsonObject>().ToDictionary(b => (string)b["id"]!, b => (Flow: (string)b["flow"]!, Hash: (string)b["hash"]!), O);
        var passed = new Dictionary<string, Kept>(O);
        var seen = new HashSet<string>(O);
        foreach (var a in answers)
        {
            var id = (string)a["behaviour"]!;
            if (!asked.TryGetValue(id, out var ask)) { problems.Add($"{id}: no behaviour {id} was asked about"); continue; }
            if (!seen.Add(id)) { problems.Add($"{id}: two answers; give one"); passed.Remove(ask.Flow); continue; }
            if (!now.TryGetValue(ask.Flow, out var about) || about.Hash != ask.Hash) { problems.Add($"{id}: the behaviour changed since the run was prepared"); continue; }
            var (kept, why) = One(a, about, ask.Hash);
            if (why is not null) problems.Add($"{id}: {why}"); else passed[ask.Flow] = kept!;
        }
        foreach (var id in asked.Keys.Where(id => !seen.Contains(id))) problems.Add($"{id}: no answer was given for it");

        var retrying = problems.Count > 0 && (bool?)state["retryUsed"] != true;
        Keep(root, result, passed);
        var left = asked.Where(x => !passed.ContainsKey(x.Value.Flow)).ToList();
        var report = new JsonObject
        {
            ["decided"] = passed.Count, ["left"] = left.Count, ["usage"] = state["usage"]!.DeepClone(), ["problems"] = new JsonArray([.. problems.Select(p => (JsonNode)p)]),
            ["summary"] = $"{passed.Count} of {asked.Count} behaviours placed by the AI{(left.Count > 0 ? $", {left.Count} left undecided" : "")}.", ["files"] = new JsonArray(KeptFile),
        };
        if (retrying)
        {
            state["retryUsed"] = true;
            state["behaviours"] = new JsonArray([.. left.Select(x => (JsonNode)new JsonObject { ["id"] = x.Key, ["flow"] = x.Value.Flow, ["hash"] = x.Value.Hash })]);
            Move(root, state, "retry", "the code check failed");
            Save(dir, state);
            var sb = new StringBuilder($"# The code check failed\n\nAnswer again for these behaviours only (the others are kept): {string.Join(", ", left.Select(x => x.Key))}. Fix every problem below; after one more check, one that still fails is left undecided:\n\n");
            foreach (var e in problems.Take(80)) sb.Append($"- {e}\n");
            File.WriteAllText(Path.Combine(dir, "feedback.md"), sb.ToString());
            var previous = Path.Combine(dir, "previous-" + OutputFile);
            if (File.Exists(outPath)) File.Move(outPath, previous, overwrite: true); else File.WriteAllText(previous, "(no output)");
            var next = Next(root, dir, "retry");
            return (report, next with { Errors = problems, Prompt = next.Prompt + $"\nYour previous attempt: {Rel(root, previous)}\nWhat to fix: {Rel(root, Path.Combine(dir, "feedback.md"))}" });
        }
        Move(root, state, "checked", problems.Count > 0 ? $"checked, {problems.Count} problems left" : "checked");
        Save(dir, state);
        return (report, new RunStep("checked", "none", Errors: problems.Count > 0 ? problems : null));

        (Kept? Kept, string? Why) One(JsonObject a, Asked about, string hash)
        {
            var (answer, feature, name) = ((string)a["answer"]!, (string?)a["feature"], ((string?)a["name"])?.Trim());
            var why = ((string)a["why"]!).Trim();
            if (FlowWords.LineProblem(why, "") is { } wp) return (null, $"why: {wp}");
            if (about.Could.Count > 0 && answer != "feature") return (null, "code narrowed it down: answer `feature` with one of those it could only be");
            if (answer == "nowhere") return (new Kept(hash, null, null, why), null);
            if (answer == "new")
            {
                if (string.IsNullOrEmpty(name)) return (null, "a new feature needs its `name`");
                if (name == BehaviourGroups.Nowhere || FlowWords.LineProblem(name, "", MaxName) is not null) return (null, $"the name isn't a few plain words of at most {MaxName} characters");
                var taken = features.FindIndex(id => byId.TryGetValue(id, out var g) && (TestPages.SameName(g.Title, name) || g.Section is { } s && TestPages.SameName(s.Title, name)));
                return taken >= 0 ? (null, $"F{taken + 1} is already that feature: answer `feature` with it") : (new Kept(hash, null, name, why), null);
            }
            if (feature is null || !int.TryParse(feature.TrimStart('F'), NumberStyles.None, CultureInfo.InvariantCulture, out var n) || !feature.StartsWith('F') || n < 1 || n > features.Count || !byId.ContainsKey(features[n - 1]))
                return (null, $"there is no feature {feature ?? "given"}: the features are F1 to F{features.Count}");
            return about.Could.Count > 0 && !about.Could.Contains(features[n - 1]) ? (null, "it could only be one of those named for it") : (new Kept(hash, features[n - 1], null, why), null);
        }
    }

    /// <summary>The answers kept: this run's over earlier ones; one for a behaviour that is gone is taken out.</summary>
    static void Keep(string root, BehaviourGroups.Result result, Dictionary<string, Kept> passed)
    {
        if (passed.Count == 0) return;
        var all = Load(root).Where(kv => result.Places.ContainsKey(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value, O);
        foreach (var (id, k) in passed) all[id] = k;
        var file = new JsonObject
        {
            ["contract"] = "groups-ai", ["version"] = 1,
            ["behaviours"] = new JsonObject(all.OrderBy(kv => kv.Key, O).Select(kv =>
            {
                var o = new JsonObject { ["hash"] = kv.Value.Hash };
                if (kv.Value.Group is { } g) o["group"] = g;
                if (kv.Value.Name is { } n) o["name"] = n;
                o["why"] = kv.Value.Why;
                return KeyValuePair.Create(kv.Key, (JsonNode?)o);
            })),
        };
        var errors = SchemaRegistry.Embedded.Validate(KeptSchema, file.ToJsonString());
        if (errors.Count > 0) throw new StangentException("bad_write", $"{KeptFile} would not be valid: {errors[0]}", ExitCodes.Failed);
        Quotes.WriteAtomic(Path.Combine(root, KeptFile), CanonicalJson.Serialize(file));
    }
}
