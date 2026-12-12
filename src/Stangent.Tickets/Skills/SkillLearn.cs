using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Graph;
using Stangent.Spec.Pages;
using Git = Stangent.Tickets.Fix.Git;

namespace Stangent.Tickets.Skills;

/// <summary>
/// D424 (4), D439: skills learned from the repo's own code, first form. <b>Code prepares</b> (<c>skills learn</c>): from the
/// code graph at HEAD, the repo's main folders by size and, in each, its families (a type in the repo with
/// <see cref="MinFamily"/> or more non-test types inheriting or implementing it), each member with <c>path:line</c>.
/// <b>An agent writes</b> (<c>stangent-skill-learner</c>, read-only in a throwaway worktree of the commit) at most
/// <see cref="MaxSkills"/> skills of at most <see cref="MaxRules"/> rules, every rule citing at least <see cref="MinCites"/>
/// lines. <b>Code checks</b> (<c>skills learn-check</c>): each citation's file is in the commit, its line exists and holds
/// the quoted text; a rule with any failing citation is dropped and listed (D111). One retry; then the passing rules are
/// written as plain, unpinned skills (<c>.claude/skills/&lt;folder&gt;/SKILL.md</c>, D437), never committed: committing is the
/// developer's confirmation (D430, D424 (3)).
/// </summary>
public static partial class SkillLearn
{
    public const string Learner = "stangent-skill-learner";
    public const string OutputSchema = "skill-learner-output.v1.json";
    public const int MaxSkills = 8;
    public const int MaxRules = 5;
    public const int MinCites = 2;
    public const int MinFamily = 3;
    public const int MinQuote = 12;
    public const int MaxRule = 500;
    public const int MaxDescription = 300;
    /// <summary>Folders listed in the input, the biggest first; the rest are counted (D111).</summary>
    public const int MaxAreas = 40;
    /// <summary>Members named per family; the rest are counted.</summary>
    public const int MembersShown = 6;
    /// <summary>A folder needs this many source files to be listed.</summary>
    public const int MinAreaFiles = 5;
    public const double DefaultUsd = 2.0;
    public const int MaxTurns = 80;
    const string InputFile = "input.md";
    const string OutputFile = "output.json";
    const string Instructions = "skill-learner.md";

    public static string RunDir(string root) => Path.Combine(root, ".stangent", "skills", "learn");
    static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    public sealed record Member(string Name, string File, int Line);
    public sealed record Family(string Base, string File, int Line, List<Member> Members);
    public sealed record Area(string Folder, int Files, List<Family> Families);

    // ---- what code picks ------------------------------------------------------------------------------------------------

    /// <summary>A path a test project or test folder holds, by its name (the graph marks test types, not always files).</summary>
    internal static bool TestPath(string path) =>
        TestFolder().IsMatch("/" + path.Replace('\\', '/'));

    [GeneratedRegex(@"/(tests?|specs?|__tests__|e2e)/|\.(tests?|specs?|integrationtests?|unittests?)/|[./](test|spec)s?\.[a-z]+$|Tests?\.cs$|Fixture\.cs$", RegexOptions.IgnoreCase)]
    private static partial Regex TestFolder();

    /// <summary>The folder a file counts under: its first three path parts' folders (<c>src/App.Core/Notifications</c>).</summary>
    internal static string AreaOf(string file)
    {
        var parts = file.Replace('\\', '/').Split('/');
        return string.Join('/', parts.Take(Math.Min(3, parts.Length - 1)));
    }

    /// <summary>The main folders and their families, from the graph: biggest folders first, families largest first.</summary>
    public static (List<Area> Areas, int MoreAreas, int MoreFamilies) Pick(CodeGraph graph)
    {
        var nodes = graph.AllNodes.GroupBy(n => n.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        bool Source(Node n) => !n.IsTest && !string.IsNullOrEmpty(n.File) && !TestPath(n.File!);
        var families = graph.AllEdges
            .Where(e => e.Kind is EdgeKind.Inherits or EdgeKind.Implements)
            .Select(e => (S: nodes.GetValueOrDefault(e.Source), T: nodes.GetValueOrDefault(e.Target)))
            .Where(x => x.S is { Kind: "type" } s && x.T is { Kind: "type" } t && Source(s) && Source(t) && s.Id != t.Id)
            .GroupBy(x => x.T!.Id, StringComparer.Ordinal)
            .Select(g => (Base: g.First().T!, Members: g.Select(x => x.S!).DistinctBy(s => s.Id).OrderBy(s => s.File, StringComparer.Ordinal).ThenBy(s => s.Line).ToList()))
            .Where(f => f.Members.Count >= MinFamily)
            .Select(f => new Family(Short(f.Base.Name), f.Base.File!.Replace('\\', '/'), f.Base.Line,
                [.. f.Members.Select(m => new Member(Short(m.Name), m.File!.Replace('\\', '/'), m.Line))]))
            .ToList();
        var files = graph.AllNodes.Where(n => n.Kind == "file" && Source(n)).Select(n => n.File!.Replace('\\', '/')).Distinct(StringComparer.Ordinal)
            .GroupBy(AreaOf, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        // A family counts under the folder most of its members sit in.
        var byArea = families.GroupBy(f => f.Members.GroupBy(m => AreaOf(m.File), StringComparer.Ordinal)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First().Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(f => f.Members.Count).ThenBy(f => f.Base, StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
        var all = files.Keys.Union(byArea.Keys)
            .Select(a => new Area(a, files.GetValueOrDefault(a), byArea.GetValueOrDefault(a) ?? []))
            .Where(a => a.Files >= MinAreaFiles || a.Families.Count > 0)
            .OrderByDescending(a => a.Files).ThenBy(a => a.Folder, StringComparer.Ordinal).ToList();
        var shown = all.Take(MaxAreas).ToList();
        return (shown, all.Count - shown.Count, all.Skip(MaxAreas).Sum(a => a.Families.Count));
    }

    static string Short(string name)
    {
        var generic = name.IndexOf('<');
        var head = generic < 0 ? name : name[..generic];
        var dot = head.LastIndexOf('.');
        return dot < 0 ? name : name[(dot + 1)..];
    }

    // ---- skills learn: prepare --------------------------------------------------------------------------------------------

    /// <summary><c>skills learn [--max-cost N|none]</c>: the input for the learner from the graph at HEAD. Without a cost choice
    /// the folders and families are counted and the command named (rule 9).</summary>
    public static (JsonObject Result, RunStep? Step) Run(StangentRepo repo, string? maxCost)
    {
        var root = repo.Root;
        double? cap = maxCost switch
        {
            null => null,
            "none" => DefaultUsd,
            var v when double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0 => d,
            _ => throw new StangentException("usage", "--max-cost takes a dollar figure (1.5) or `none`.", ExitCodes.Usage),
        };
        var graph = GraphStore.Load(GraphStore.PathFor(repo))
            ?? throw new StangentException("no_graph", "No code graph: run `stangent graph build` first.", ExitCodes.NotFound);
        var head = Stangent.Graph.Git.Head(root);
        if (head.Length == 0) throw new StangentException("no_commit", "skills learn needs a git commit: the learner reads the code at HEAD and code checks its citations there.", ExitCodes.Usage);
        if (graph.Commit != head)
            throw new StangentException("graph_stale", $"The code graph is from {Abbrev(graph.Commit)}, not HEAD ({Abbrev(head)}): run `stangent graph build` first.", ExitCodes.Usage);
        var (areas, moreAreas, moreFamilies) = Pick(graph);
        var result = new JsonObject
        {
            ["commit"] = head, ["areas"] = areas.Count, ["families"] = areas.Sum(a => a.Families.Count),
            ["moreAreas"] = moreAreas, ["moreFamilies"] = moreFamilies,
        };
        if (cap is null)
        {
            result["summary"] = $"{areas.Count} folders and {areas.Sum(a => a.Families.Count)} families ready for the learner, which an AI runs (paid, rule 9).";
            result["next"] = $"Choose a cost cap: `plugin/scripts/skills-learn-run.sh --max-cost 2` (or `--max-cost none` for the learner's own ${DefaultUsd.ToString(CultureInfo.InvariantCulture)}).";
            return (result, null);
        }
        var step = Prepare(repo, head, areas, moreAreas, moreFamilies, cap.Value, maxCost == "none");
        result["summary"] = $"{areas.Count} folders and {areas.Sum(a => a.Families.Count)} families prepared for the learner at {Abbrev(head)}.";
        return (result, step);
    }

    static string Abbrev(string commit) => commit.Length > 10 ? commit[..10] : commit;

    internal static string Input(string commit, List<Area> areas, int moreAreas, int moreFamilies)
    {
        var sb = new StringBuilder("# Instructions\n\n").Append(AiStep.Instructions(Instructions));
        sb.Append($"\n# The repo's main folders at {Abbrev(commit)}\n\n");
        sb.Append("Biggest first, with the number of source files (tests left out) and, under each, its families: the base, then the types built on it.\n\n");
        foreach (var a in areas)
        {
            sb.Append($"## `{a.Folder}/` · {a.Files} files\n\n");
            foreach (var f in a.Families)
            {
                sb.Append($"- **{f.Base}** (`{f.File}:{f.Line}`), {f.Members.Count} types: ");
                sb.Append(string.Join(", ", f.Members.Take(MembersShown).Select(m => $"{m.Name} (`{m.File}:{m.Line}`)")));
                if (f.Members.Count > MembersShown) sb.Append($", and {f.Members.Count - MembersShown} more");
                sb.Append('\n');
            }
            if (a.Families.Count > 0) sb.Append('\n');
        }
        if (moreAreas > 0) sb.Append($"Not listed: {moreAreas} smaller folders holding {moreFamilies} families.\n\n");
        sb.Append("# Output schema\n\n```json\n").Append(SchemaRegistry.EmbeddedText(OutputSchema).TrimEnd('\n')).Append("\n```\n");
        return sb.ToString();
    }

    static RunStep Prepare(StangentRepo repo, string commit, List<Area> areas, int moreAreas, int moreFamilies, double cap, bool none)
    {
        var root = repo.Root;
        var dir = RunDir(root);
        Stangent.Core.RunShelf.Clear(dir);   // AU.2: an earlier run is kept under .stangent/runs/
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, InputFile), Input(commit, areas, moreAreas, moreFamilies));
        var state = new JsonObject
        {
            ["commit"] = commit, ["capUsd"] = cap, ["capChosen"] = none ? "none" : "usd",
            ["areas"] = areas.Count, ["retryUsed"] = false, ["usage"] = Usage.None.ToJson(),
        };
        MoveStage(root, state, "prepared", $"{areas.Count} folders at {Abbrev(commit)}");
        Save(dir, state);
        return Next(root, dir, "prepared");
    }

    static RunStep Next(string root, string dir, string status) => new(status, "learn", Learner,
        $"Input: {Rel(root, Path.Combine(dir, InputFile))}\nWrite your JSON to: {Rel(root, Path.Combine(dir, OutputFile))}",
        Rel(root, Path.Combine(dir, OutputFile)), Schema: OutputSchema);

    static void MoveStage(string root, JsonObject state, string to, string reason) =>
        StateChanges.Apply(root, state, StateKinds.SkillLearnRun, "learn", to, StateActor.Code("stangent skills learn"), reason);

    static void Save(string dir, JsonObject state) => Quotes.WriteAtomic(Path.Combine(dir, "state.json"), CanonicalJson.Serialize(state));

    /// <summary>The learner's limits: read-only search of the repo, never stangent's folder or git's, structured output, and
    /// what is left of the run's cap. Paths absolute (D89); the driver swaps in its throwaway worktree.</summary>
    public static JsonObject DriverLimits(StangentRepo repo)
    {
        var root = Proof.ClaudeRules.Absolute(repo.Root);
        var state = PageRun.LoadJson(Path.Combine(RunDir(repo.Root), "state.json")) as JsonObject;
        var cap = (double?)state?["capUsd"] ?? DefaultUsd;
        var spent = state is null ? 0 : Usage.FromJson(state["usage"]).CostUsd;
        return new JsonObject
        {
            ["root"] = root,
            ["tools"] = "Read,Grep,Glob",
            ["allowedTools"] = new JsonArray($"Read({root}/**)"),
            ["disallowedTools"] = new JsonArray($"Read({root}/.stangent/**)", $"Read({root}/.git/**)"),
            ["permissionMode"] = "dontAsk",
            ["maxTurns"] = MaxTurns,
            ["maxBudgetUsd"] = Usage.Budget(cap - spent),
        };
    }

    // ---- skills learn-check -------------------------------------------------------------------------------------------------

    public sealed record Rule(string Text, List<(string At, string Quote)> Cites);
    public sealed record Learned(string Folder, string Description, List<Rule> Rules);

    /// <summary>
    /// <c>skills learn-check</c>: every skill and rule checked by code at the prepared commit. A rule with any failing citation
    /// is dropped. Problems get one retry; after it the passing rules are written as skills and the rest listed.
    /// </summary>
    public static (JsonObject Result, RunStep Step) Check(StangentRepo repo, Usage? usage)
    {
        var root = repo.Root;
        var dir = RunDir(root);
        var state = PageRun.LoadJson(Path.Combine(dir, "state.json")) as JsonObject
            ?? throw new StangentException("not_prepared", "No learn run: run `stangent skills learn --max-cost <usd>` first.", ExitCodes.Usage);
        var stage = (string?)state["stage"];
        if (stage is "checked" or "failed") return (new JsonObject { ["run"] = stage }, new RunStep("current", "none"));
        var outPath = Path.Combine(dir, OutputFile);
        if (stage == "retry" && usage is null && !File.Exists(outPath))
            throw new StangentException("no_output", $"The retry has no answer yet ({Rel(root, outPath)}). Run the learner with the retry's prompt, or pass --usage for a call that returned nothing.", ExitCodes.Usage);
        state["usage"] = Usage.FromJson(state["usage"]).Add(usage ?? Usage.None).ToJson();
        var commit = (string)state["commit"]!;

        var errors = new List<string>();
        var output = PageChecks.Parse(File.Exists(outPath) ? File.ReadAllText(outPath) : "", errors) as JsonObject;
        if (errors.Count == 0 && output is null) errors.Add("The output isn't a JSON object.");
        if (errors.Count == 0) errors.AddRange(SchemaRegistry.Embedded.ValidateDeep(OutputSchema, output!.ToJsonString()).Select(e => $"Schema: {e}"));
        if (output is null && (!File.Exists(outPath) || new FileInfo(outPath).Length == 0))
            errors.Insert(0, "You returned no answer (most likely you ran out of turns or budget). This time, answer with fewer, well-checked rules.");

        var problems = new List<string>(errors);
        var kept = new List<Learned>();
        var dropped = new List<string>();
        if (errors.Count == 0)
        {
            var lines = new LineReader(root, commit);
            var folders = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in output!["skills"]!.AsArray().OfType<JsonObject>())
            {
                var folder = (string)s["folder"]!;
                var description = Flat((string)s["description"]!);
                if (!folders.Add(folder)) { problems.Add($"{folder}: two skills with this folder; give one"); continue; }
                if (FolderProblem(root, folder) is { } fp) { problems.Add($"{folder}: {fp}"); dropped.Add($"{folder}: {fp}"); continue; }
                if (description.Length > MaxDescription) { problems.Add($"{folder}: the description is {description.Length} characters; keep it to {MaxDescription}"); dropped.Add($"{folder}: description too long"); continue; }
                if (!description.StartsWith("Use when", StringComparison.OrdinalIgnoreCase)) problems.Add($"{folder}: the description should start with \"Use when changing\" and name its folders (kept)");
                var rules = new List<Rule>();
                var n = 0;
                foreach (var r in s["rules"]!.AsArray().OfType<JsonObject>())
                {
                    n++;
                    var text = Flat((string)r["rule"]!);
                    var cites = r["cites"]!.AsArray().OfType<JsonObject>().Select(c => ((string)c["at"]!, (string)c["quote"]!)).ToList();
                    var why = RuleProblems(text, cites, lines);
                    if (why.Count == 0) { rules.Add(new Rule(text, cites)); continue; }
                    foreach (var w in why) problems.Add($"{folder} rule {n}: {w}");
                    dropped.Add($"{folder} rule {n}: {why[0]}");
                }
                if (rules.Count > 0) kept.Add(new Learned(folder, description, rules));
                else dropped.Add($"{folder}: no rule passed, so no skill");
            }
        }

        // A description that doesn't start right is reported, never a reason to retry on its own.
        var retryWorthy = problems.Where(p => !p.EndsWith("(kept)", StringComparison.Ordinal)).ToList();
        if (retryWorthy.Count > 0 && (bool?)state["retryUsed"] != true)
        {
            state["retryUsed"] = true;
            MoveStage(root, state, "retry", "the code check failed");
            Save(dir, state);
            var sb = new StringBuilder("# The code check failed\n\nWrite the whole answer again, fixing every problem below (rules that passed may stay as they were). After one more check, a rule that still fails is dropped:\n\n");
            foreach (var e in problems.Take(80)) sb.Append($"- {e}\n");
            File.WriteAllText(Path.Combine(dir, "feedback.md"), sb.ToString());
            var previous = Path.Combine(dir, "previous-" + OutputFile);
            if (File.Exists(outPath)) File.Move(outPath, previous, overwrite: true); else File.WriteAllText(previous, "(no output)");
            var next = Next(root, dir, "retry");
            var retryReport = new JsonObject
            {
                ["run"] = "retry", ["problems"] = new JsonArray([.. problems.Select(p => (JsonNode)p)]),
                ["summary"] = $"{problems.Count} problems; the learner gets one retry.",
            };
            return (retryReport, next with { Errors = problems, Prompt = next.Prompt + $"\nYour previous attempt: {Rel(root, previous)}\nWhat to fix: {Rel(root, Path.Combine(dir, "feedback.md"))}" });
        }

        var written = new JsonArray();
        foreach (var l in kept)
        {
            var path = Path.Combine(root, ProjectInstructions.SkillsDir, l.Folder, "SKILL.md");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Quotes.WriteAtomic(path, SkillFile(l, commit));
            written.Add((JsonNode)Rel(root, path));
        }
        var record = new JsonObject
        {
            ["commit"] = commit,
            ["skills"] = new JsonArray([.. kept.Select(l => (JsonNode)new JsonObject { ["folder"] = l.Folder, ["rules"] = l.Rules.Count })]),
            ["dropped"] = new JsonArray([.. dropped.Select(d => (JsonNode)d)]),
            ["usage"] = state["usage"]!.DeepClone(),
        };
        Quotes.WriteAtomic(Path.Combine(dir, "learned.json"), CanonicalJson.Serialize(record));
        var final = kept.Count > 0 ? "checked" : "failed";
        MoveStage(root, state, final, kept.Count > 0 ? $"{kept.Sum(l => l.Rules.Count)} rules in {kept.Count} skills, {dropped.Count} dropped" : "no rule passed");
        Save(dir, state);
        var report = new JsonObject
        {
            ["run"] = final, ["commit"] = commit, ["written"] = written,
            ["rules"] = kept.Sum(l => l.Rules.Count),
            ["dropped"] = new JsonArray([.. dropped.Select(d => (JsonNode)d)]),
            ["problems"] = new JsonArray([.. problems.Select(p => (JsonNode)p)]),
            ["summary"] = kept.Count > 0
                ? $"{kept.Sum(l => l.Rules.Count)} rules in {kept.Count} skills written, {dropped.Count} dropped."
                : "No rule passed the check; nothing written.",
            ["next"] = kept.Count > 0
                ? "Read each skill, edit or delete what you disagree with, then commit .claude/skills/: committing is the confirmation, and nothing reaches an agent before it (D430)."
                : null,
        };
        return (report, new RunStep(final, "none", Errors: problems.Count > 0 ? problems : null));
    }

    static string Flat(string text) => Regex.Replace(text.Trim(), @"\s+", " ");

    /// <summary>Why a folder can't take a learned skill, or null: a name Claude Code or Stangent already uses, or a folder the
    /// repo already has (a learned skill never writes over one).</summary>
    internal static string? FolderProblem(string root, string folder)
    {
        if (folder is "design" or "ui-design") return "that name is taken (Claude Code's own `design`, Stangent's `ui-design`); pick another";
        if (Directory.Exists(Path.Combine(root, ProjectInstructions.SkillsDir, folder))) return $"{ProjectInstructions.SkillsDir}/{folder}/ exists already; pick another folder";
        return null;
    }

    /// <summary>What's wrong with one rule: too long, too few distinct citations, or a citation whose file, line or quote
    /// doesn't match the commit.</summary>
    internal static List<string> RuleProblems(string text, List<(string At, string Quote)> cites, LineReader lines)
    {
        var why = new List<string>();
        if (text.Length > MaxRule) why.Add($"the rule is {text.Length} characters; keep it to {MaxRule}");
        if (cites.Select(c => c.At).Distinct(StringComparer.Ordinal).Count() < MinCites)
            why.Add($"it cites {cites.Select(c => c.At).Distinct(StringComparer.Ordinal).Count()} distinct lines; cite at least {MinCites} places that show it");
        foreach (var (at, quote) in cites)
            if (lines.CiteProblem(at, quote) is { } cp) why.Add($"`{at}`: {cp}");
        return why;
    }

    /// <summary>Reads files at one commit, each once.</summary>
    internal sealed class LineReader(string root, string commit)
    {
        readonly Dictionary<string, string[]?> files = new(StringComparer.Ordinal);

        public string[]? Lines(string path)
        {
            if (files.TryGetValue(path, out var cached)) return cached;
            var r = Git.Run(root, "show", $"{commit}:./{path}");
            var lines = r.Ok ? r.Out.Replace("\r\n", "\n").Split('\n') : null;
            files[path] = lines;
            return lines;
        }

        /// <summary>Why <paramref name="at"/> (<c>path:line</c>) doesn't hold <paramref name="quote"/>, or null.</summary>
        public string? CiteProblem(string at, string quote)
        {
            var colon = at.LastIndexOf(':');
            if (colon <= 0 || !int.TryParse(at[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var line) || line < 1)
                return "not path:line";
            var path = at[..colon].Replace('\\', '/').TrimStart('/');
            if (path.StartsWith("./", StringComparison.Ordinal)) path = path[2..];
            if (path.Contains("..", StringComparison.Ordinal) || path.StartsWith(".stangent/", StringComparison.Ordinal)) return "not a path in the repo";
            var lines = Lines(path);
            if (lines is null) return $"no file {path} in the commit";
            if (line > lines.Length) return $"{path} has {lines.Length} lines";
            var want = Squash(quote);
            if (want.Length < MinQuote) return $"the quote is {want.Length} characters; quote at least {MinQuote} of the line";
            var have = Squash(lines[line - 1]);
            if (have.Contains(want, StringComparison.Ordinal)) return null;
            // Say where it is when it's nearby: the usual slip is a line number one or two off.
            for (var d = 1; d <= 3; d++)
                foreach (var near in new[] { line - d, line + d })
                    if (near >= 1 && near <= lines.Length && Squash(lines[near - 1]).Contains(want, StringComparison.Ordinal))
                        return $"line {line} doesn't hold the quote; line {near} does";
            return $"line {line} doesn't hold the quote (it reads `{Clip(lines[line - 1].Trim())}`)";
        }

        static string Squash(string s) => Regex.Replace(s.Trim(), @"\s+", " ");
        static string Clip(string s) => s.Length > 120 ? s[..120] + "…" : s;
    }

    /// <summary>The skill file: front matter Claude Code and <see cref="ProjectInstructions.Parse"/> read, where it came from,
    /// and each rule with its citations.</summary>
    internal static string SkillFile(Learned l, string commit)
    {
        var sb = new StringBuilder("---\n");
        sb.Append($"name: {l.Folder}\n");
        sb.Append($"description: \"{l.Description.Replace("\"", "'", StringComparison.Ordinal)}\"\n");
        sb.Append("---\n\n");
        sb.Append($"# {string.Join(' ', l.Folder.Split('-').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w))}\n\n");
        sb.Append($"Learned from this repo's code at `{Abbrev(commit)}` by `stangent skills learn` (D439). Code checked every cited line at that commit; ");
        sb.Append("the lines may have moved since. Edit or delete any rule you disagree with before committing.\n\n");
        var i = 0;
        foreach (var r in l.Rules)
        {
            sb.Append($"{++i}. {r.Text}\n");
            foreach (var (at, quote) in r.Cites) sb.Append($"   - `{at}`: `{quote.Trim().Replace("`", "'", StringComparison.Ordinal)}`\n");
        }
        return sb.ToString();
    }
}
