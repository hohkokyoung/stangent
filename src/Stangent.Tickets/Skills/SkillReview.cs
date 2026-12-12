using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Spec.Pages;

namespace Stangent.Tickets.Skills;

/// <summary>
/// D442, D443: a change checked against the repo's own committed rules. <b>Code prepares</b> (<c>skills review --diff</c>):
/// the rule files <see cref="ProjectInstructions.Find"/> reads (standing files, every skill's <c>SKILL.md</c>, pinned packs
/// included since a reviewer writes no code (D438), <c>DESIGN.md</c>) and the change with its added lines numbered on the new
/// side. <b>An agent answers</b> (<c>stangent-skill-reviewer</c>, read-only in a throwaway worktree of HEAD, the change
/// committed there). <b>Code checks</b> (<c>skills review-check</c>): each finding's rule is quoted word for word (whitespace
/// aside) from one rule file, its <c>at</c> is a line the change adds and holds the quoted code; a finding that fails is
/// dropped and listed (D111). One retry, as <see cref="SkillLearn"/>. D442 (1), D446: the fix loop's <c>standards</c> check runs
/// the same prepare and check in the ticket's own folder (<see cref="Begin"/>, <see cref="CheckIn"/>), on the fixer's worktree.
/// </summary>
public static partial class SkillReview
{
    public const string Reviewer = "stangent-skill-reviewer";
    public const string OutputSchema = "skill-reviewer-output.v1.json";
    public const int MinRuleQuote = 20;
    public const int MinCodeQuote = 12;
    public const double DefaultUsd = 0.3;
    public const int MaxTurns = 20;
    /// <summary>A change bigger than this is refused: one review call can't read it well, and the loop's diffs are small.</summary>
    public const int MaxDiffChars = 60_000;
    const string InputFile = "input.md";
    const string OutputFile = "output.json";
    const string Instructions = "skill-reviewer.md";

    public static string RunDir(string root) => Path.Combine(root, ".stangent", "skills", "review");
    static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    public sealed record RuleFile(string Path, string Text);

    // ---- the change -------------------------------------------------------------------------------------------------------

    /// <summary>One file of a unified diff: its new path and its hunks' lines, each with its new-side number (null for a
    /// removed line) and kind (<c>+</c>, <c>-</c>, space).</summary>
    public sealed record DiffFile(string Path, List<(char Kind, int? Line, string Text)> Lines)
    {
        public Dictionary<int, string> Added
        {
            get
            {
                var added = new Dictionary<int, string>();
                foreach (var l in Lines.Where(l => l.Kind == '+')) added.TryAdd(l.Line!.Value, l.Text);
                return added;
            }
        }
    }

    /// <summary>Reads a git unified diff. Deleted files are left out (nothing added); binary files have no lines.</summary>
    public static List<DiffFile> ParseDiff(string diff)
    {
        var files = new List<DiffFile>();
        DiffFile? current = null;
        int next = 0;
        var inHunk = false;
        foreach (var raw in diff.Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.StartsWith("diff --git ", StringComparison.Ordinal)) { current = null; inHunk = false; continue; }
            if (!inHunk && raw.StartsWith("+++ ", StringComparison.Ordinal))
            {
                var path = raw[4..].Trim();
                if (path == "/dev/null") { current = null; continue; }
                if (path.Length > 1 && path[0] == '"' && path[^1] == '"') path = path[1..^1];   // git quotes unusual names
                if (path.StartsWith("b/", StringComparison.Ordinal)) path = path[2..];
                // One path twice (patches joined end to end): its lines go on the same file.
                current = files.FirstOrDefault(f => f.Path == path);
                if (current is null) { current = new DiffFile(path, []); files.Add(current); }
                continue;
            }
            var hunk = HunkHeader().Match(raw);
            if (hunk.Success) { next = int.Parse(hunk.Groups[1].Value, CultureInfo.InvariantCulture); inHunk = current is not null; continue; }
            if (!inHunk || current is null) continue;
            // An empty line in a hunk is an unchanged blank line whose leading space an editor stripped.
            if (raw.Length == 0) { current.Lines.Add((' ', next++, "")); continue; }
            switch (raw[0])
            {
                case '+': current.Lines.Add(('+', next++, raw[1..])); break;
                case ' ': current.Lines.Add((' ', next++, raw[1..])); break;
                case '-': current.Lines.Add(('-', null, raw[1..])); break;
                case '\\': break;
                default: inHunk = false; break;
            }
        }
        return files;
    }

    [GeneratedRegex(@"^@@ -\d+(?:,\d+)? \+(\d+)(?:,\d+)? @@")]
    private static partial Regex HunkHeader();

    // ---- skills review: prepare ---------------------------------------------------------------------------------------------

    /// <summary>The rule files: standing files, each skill's <c>SKILL.md</c> (pinned or not) and <c>DESIGN.md</c>, tracked only.</summary>
    public static List<RuleFile> Rules(string root)
    {
        var found = ProjectInstructions.Find(root);
        var files = found.Standing.Select(s => new RuleFile(s.Path, s.Text)).ToList();
        foreach (var s in found.Skills)
            if (File.Exists(Path.Combine(root, s.Path))) files.Add(new RuleFile(s.Path, File.ReadAllText(Path.Combine(root, s.Path))));
        return files;
    }

    /// <summary><c>skills review --diff &lt;file&gt; [--max-cost N|none]</c>. Without a cost choice the rule files and the change
    /// are counted and the command named (rule 9).</summary>
    public static (JsonObject Result, RunStep? Step) Run(StangentRepo repo, string diffPath, string? maxCost)
    {
        var root = repo.Root;
        double? cap = maxCost switch
        {
            null => null,
            "none" => DefaultUsd,
            var v when double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0 => d,
            _ => throw new StangentException("usage", "--max-cost takes a dollar figure (0.3) or `none`.", ExitCodes.Usage),
        };
        if (!File.Exists(diffPath)) throw new StangentException("no_diff", $"No diff at {diffPath}.", ExitCodes.NotFound);
        var diff = File.ReadAllText(diffPath);
        if (diff.Length > MaxDiffChars)
            throw new StangentException("diff_too_big", $"The change is {diff.Length} characters; one review reads at most {MaxDiffChars}.", ExitCodes.Usage);
        var files = ParseDiff(diff);
        var added = files.Sum(f => f.Added.Count);
        if (added == 0) throw new StangentException("nothing_added", "The diff adds no lines, so there's nothing to check.", ExitCodes.Usage);
        var rules = Rules(root);
        if (rules.Count == 0)
            throw new StangentException("no_rules", "No committed rule files (CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against.", ExitCodes.NotFound);
        var result = new JsonObject
        {
            ["ruleFiles"] = new JsonArray([.. rules.Select(r => (JsonNode)r.Path)]),
            ["files"] = files.Count, ["addedLines"] = added,
        };
        if (cap is null)
        {
            result["summary"] = $"{added} added lines in {files.Count} files ready to check against {rules.Count} rule files, which an AI does (paid, rule 9).";
            result["next"] = $"Choose a cost cap: `plugin/scripts/skills-review-run.sh --diff {diffPath} --max-cost 0.3` (or `--max-cost none` for the reviewer's own ${DefaultUsd.ToString(CultureInfo.InvariantCulture)}).";
            return (result, null);
        }
        var dir = RunDir(root);
        Begin(root, StandaloneId, dir, diff, rules, files, cap.Value, maxCost == "none" ? "none" : "usd");
        result["summary"] = $"{added} added lines in {files.Count} files prepared for the reviewer against {rules.Count} rule files.";
        return (result, Next(root, dir, "prepared"));
    }

    /// <summary>The <c>skills review</c> run's own id in the state history; a fix loop's run is <c>fix/&lt;KEY&gt;</c>.</summary>
    const string StandaloneId = "review";

    /// <summary>A review prepared in <paramref name="dir"/> (emptied first): the change, the reviewer's input, its state.
    /// <paramref name="stateRoot"/> holds the state history, where the run is <paramref name="id"/>.</summary>
    public static void Begin(string stateRoot, string id, string dir, string diff, List<RuleFile> rules, List<DiffFile> files, double cap, string capChosen)
    {
        Stangent.Core.RunShelf.Clear(dir);   // AU.2: an earlier run is kept under .stangent/runs/
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "change.diff"), diff);
        File.WriteAllText(Path.Combine(dir, InputFile), Input(rules, files));
        var added = files.Sum(f => f.Added.Count);
        var state = new JsonObject
        {
            ["id"] = id, ["capUsd"] = cap, ["capChosen"] = capChosen,
            ["ruleFiles"] = rules.Count, ["addedLines"] = added, ["retryUsed"] = false, ["usage"] = Usage.None.ToJson(),
        };
        MoveStage(stateRoot, state, "prepared", $"{added} added lines, {rules.Count} rule files");
        Save(dir, state);
    }

    public static string InputPath(string dir) => Path.Combine(dir, InputFile);
    public static string OutputPath(string dir) => Path.Combine(dir, OutputFile);
    public static string PreviousPath(string dir) => Path.Combine(dir, "previous-" + OutputFile);
    public static string FeedbackPath(string dir) => Path.Combine(dir, "feedback.md");

    /// <summary>A call's cost added to the review's state with no check: a call the driver stopped after (a cap, a limit, an
    /// error), so a later run counts what it spent (fresh check, D557).</summary>
    public static void Record(string dir, Usage usage)
    {
        if (PageRun.LoadJson(Path.Combine(dir, "state.json")) is not JsonObject state) return;
        state["usage"] = Usage.FromJson(state["usage"]).Add(usage).ToJson();
        Save(dir, state);
    }

    /// <summary>The stage a review prepared in <paramref name="dir"/> is at (prepared, retry, checked, failed).</summary>
    public static string? Stage(string dir) => (string?)(PageRun.LoadJson(Path.Combine(dir, "state.json")) as JsonObject)?["stage"];

    internal static string Input(List<RuleFile> rules, List<DiffFile> files)
    {
        var sb = new StringBuilder("# Instructions\n\n").Append(AiStep.Instructions(Instructions));
        sb.Append("\n# The repo's rule files\n\n");
        foreach (var r in rules)
        {
            var text = r.Text.Length > ProjectInstructions.StandingCap ? r.Text[..ProjectInstructions.StandingCap] + "\n\n(cut here; read the rest in the file)\n" : r.Text;
            sb.Append($"## `{r.Path}`\n\n````markdown\n{text.TrimEnd('\n')}\n````\n\n");
        }
        sb.Append("# The change\n\nEach file's changed lines: `+` added, with its line number on the new side; `-` removed; ` ` unchanged around them.\n\n");
        foreach (var f in files)
        {
            sb.Append($"## `{f.Path}`\n\n");
            var lines = new StringBuilder();
            foreach (var (kind, line, text) in f.Lines)
                lines.Append(kind).Append(' ').Append(line is { } n ? n.ToString(CultureInfo.InvariantCulture).PadLeft(5) : "     ").Append("  ").Append(text).Append('\n');
            sb.Append(Untrusted.Block($"the change to {f.Path}", lines.ToString())).Append('\n');
        }
        sb.Append("# Output schema\n\n```json\n").Append(SchemaRegistry.EmbeddedText(OutputSchema).TrimEnd('\n')).Append("\n```\n");
        return sb.ToString();
    }

    /// <summary>The reviewer's step for a review prepared in <paramref name="dir"/>: its input, where it writes, its schema.</summary>
    public static RunStep Next(string root, string dir, string status) => new(status, "review", Reviewer,
        $"Input: {Rel(root, Path.Combine(dir, InputFile))}\nWrite your JSON to: {Rel(root, Path.Combine(dir, OutputFile))}",
        Rel(root, Path.Combine(dir, OutputFile)), Schema: OutputSchema);

    static void MoveStage(string root, JsonObject state, string to, string reason) =>
        StateChanges.Apply(root, state, StateKinds.SkillReviewRun, (string?)state["id"] ?? StandaloneId, to,
            StateActor.Code(Actor((string?)state["id"])), reason);

    /// <summary>Who runs a review, by its id: <c>review</c> (<c>skills review</c>), <c>pr/&lt;n&gt;</c> (a PR review's part,
    /// D542), <c>fix/&lt;KEY&gt;</c> (the fix loop's standards check).</summary>
    static string Actor(string? id) => id switch
    {
        null or StandaloneId => "stangent skills review",
        _ when id.StartsWith("pr/", StringComparison.Ordinal) => "stangent pr review",
        _ => "stangent fix standards",
    };

    static void Save(string dir, JsonObject state) => Quotes.WriteAtomic(Path.Combine(dir, "state.json"), CanonicalJson.Serialize(state));

    /// <summary>The reviewer's limits, as <see cref="SkillLearn.DriverLimits"/>: read-only search, a few turns, what's left of the cap.</summary>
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

    // ---- skills review-check ------------------------------------------------------------------------------------------------

    public sealed record Finding(string Rule, string RuleFile, string At, string Code, string Why);

    /// <summary><c>skills review-check</c>: every finding checked by code against the rule files and the change prepared.</summary>
    public static (JsonObject Result, RunStep Step) Check(StangentRepo repo, Usage? usage) => CheckIn(repo.Root, repo.Root, RunDir(repo.Root), usage);

    /// <summary>The check of a review prepared by <see cref="Begin"/> in <paramref name="dir"/>, its rules read from
    /// <paramref name="rulesRoot"/> (the folder the change was made in) and its state history under <paramref name="stateRoot"/>.</summary>
    public static (JsonObject Result, RunStep Step) CheckIn(string stateRoot, string rulesRoot, string dir, Usage? usage) =>
        CheckWith(stateRoot, () => Rules(rulesRoot), dir, usage);

    /// <summary>The check of a review prepared by <see cref="Begin"/> in <paramref name="dir"/> against the rule files
    /// <paramref name="rules"/> gives (a PR review's: the base's, read from git, D542).
    /// <paramref name="allowRetry"/> false (no money left for one) makes this check the last, as after the retry.</summary>
    public static (JsonObject Result, RunStep Step) CheckWith(string stateRoot, Func<List<RuleFile>> rules, string dir, Usage? usage, bool allowRetry = true)
    {
        var root = stateRoot;
        var state = PageRun.LoadJson(Path.Combine(dir, "state.json")) as JsonObject
            ?? throw new StangentException("not_prepared", "No review run: run `stangent skills review --diff <file> --max-cost <usd>` first.", ExitCodes.Usage);
        var stage = (string?)state["stage"];
        if (stage is "checked" or "failed")
        {
            // A second call for a review already checked (a crash before its caller saved) still cost money (fresh check, D561).
            if (usage is not null) { state["usage"] = Usage.FromJson(state["usage"]).Add(usage).ToJson(); Save(dir, state); }
            return (new JsonObject { ["run"] = stage }, new RunStep("current", "none"));
        }
        var outPath = Path.Combine(dir, OutputFile);
        if (stage == "retry" && usage is null && !File.Exists(outPath))
            throw new StangentException("no_output", $"The retry has no answer yet ({Rel(root, outPath)}). Run the reviewer with the retry's prompt, or pass --usage for a call that returned nothing.", ExitCodes.Usage);
        state["usage"] = Usage.FromJson(state["usage"]).Add(usage ?? Usage.None).ToJson();

        var errors = new List<string>();
        var output = PageChecks.Parse(File.Exists(outPath) ? File.ReadAllText(outPath) : "", errors) as JsonObject;
        if (errors.Count == 0 && output is null) errors.Add("The output isn't a JSON object.");
        if (errors.Count == 0) errors.AddRange(SchemaRegistry.Embedded.ValidateDeep(OutputSchema, output!.ToJsonString()).Select(e => $"Schema: {e}"));
        if (output is null && (!File.Exists(outPath) || new FileInfo(outPath).Length == 0))
            errors.Insert(0, "You returned no answer (most likely you ran out of turns or budget). This time, answer sooner; no findings is a valid answer.");

        var problems = new List<string>(errors);
        var kept = new List<Finding>();
        var dropped = new List<string>();
        if (errors.Count == 0)
        {
            var ruleFiles = rules();
            var files = ParseDiff(File.ReadAllText(Path.Combine(dir, "change.diff")));
            var n = 0;
            foreach (var f in output!["findings"]!.AsArray().OfType<JsonObject>())
            {
                n++;
                var (finding, why) = CheckOne((string)f["rule"]!, (string)f["at"]!, (string)f["code"]!, Flat((string)f["why"]!), ruleFiles, files);
                if (finding is not null) { kept.Add(finding); continue; }
                problems.Add($"finding {n}: {why}");
                dropped.Add($"finding {n} (`{(string)f["at"]!}`): {why}");
            }
        }

        if (problems.Count > 0 && (bool?)state["retryUsed"] != true && allowRetry)
        {
            state["retryUsed"] = true;
            MoveStage(root, state, "retry", "the code check failed");
            Save(dir, state);
            var sb = new StringBuilder("# The code check failed\n\nWrite the whole answer again, fixing every problem below (findings that passed may stay as they were; drop one you can't support). After one more check, a finding that still fails is dropped:\n\n");
            foreach (var e in problems.Take(40)) sb.Append($"- {e}\n");
            File.WriteAllText(Path.Combine(dir, "feedback.md"), sb.ToString());
            var previous = Path.Combine(dir, "previous-" + OutputFile);
            if (File.Exists(outPath)) File.Move(outPath, previous, overwrite: true); else File.WriteAllText(previous, "(no output)");
            var next = Next(root, dir, "retry");
            var retryReport = new JsonObject
            {
                ["run"] = "retry", ["problems"] = new JsonArray([.. problems.Select(p => (JsonNode)p)]),
                ["summary"] = $"{problems.Count} problems; the reviewer gets one retry.",
            };
            return (retryReport, next with { Errors = problems, Prompt = next.Prompt + $"\nYour previous attempt: {Rel(root, previous)}\nWhat to fix: {Rel(root, Path.Combine(dir, "feedback.md"))}" });
        }

        // An answer that never parsed fails the run; one whose findings were all dropped is a checked run with none kept.
        var final = errors.Count > 0 ? "failed" : "checked";
        var findings = new JsonArray([.. kept.Select(k => (JsonNode)new JsonObject
        {
            ["rule"] = k.Rule, ["ruleFile"] = k.RuleFile, ["at"] = k.At, ["code"] = k.Code, ["why"] = k.Why,
        })]);
        var record = new JsonObject
        {
            ["run"] = final, ["findings"] = findings,
            ["dropped"] = new JsonArray([.. dropped.Select(d => (JsonNode)d)]),
            ["usage"] = state["usage"]!.DeepClone(),
        };
        Quotes.WriteAtomic(Path.Combine(dir, "findings.json"), CanonicalJson.Serialize(record));
        MoveStage(root, state, final, final == "failed" ? "no usable answer" : $"{kept.Count} findings kept, {dropped.Count} dropped");
        Save(dir, state);
        var report = new JsonObject
        {
            ["run"] = final, ["findings"] = findings.DeepClone(),
            ["dropped"] = new JsonArray([.. dropped.Select(d => (JsonNode)d)]),
            ["problems"] = new JsonArray([.. problems.Select(p => (JsonNode)p)]),
            ["summary"] = final == "failed" ? "The reviewer gave no usable answer." : kept.Count == 0
                ? $"The change breaks none of the rules ({dropped.Count} findings dropped by the code check)."
                : $"{kept.Count} rule breaks found, {dropped.Count} dropped by the code check.",
        };
        return (report, new RunStep(final, "none", Errors: problems.Count > 0 ? problems : null));
    }

    /// <summary>One finding against the rule files and the change: the kept finding, or why it's dropped.</summary>
    internal static (Finding? Finding, string? Why) CheckOne(string rule, string at, string code, string why, List<RuleFile> rules, List<DiffFile> files)
    {
        var wantRule = Squash(rule);
        if (wantRule.Length < MinRuleQuote) return (null, $"the rule quote is {wantRule.Length} characters; quote at least {MinRuleQuote} of the rule");
        var from = rules.FirstOrDefault(r => Squash(r.Text).Contains(wantRule, StringComparison.Ordinal));
        if (from is null) return (null, "the rule isn't quoted word for word from any rule file");
        var colon = at.LastIndexOf(':');
        if (colon <= 0 || !int.TryParse(at[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var line) || line < 1)
            return (null, "`at` is not path:line");
        var path = at[..colon].Replace('\\', '/').TrimStart('/');
        if (path.StartsWith("./", StringComparison.Ordinal)) path = path[2..];
        var file = files.FirstOrDefault(f => f.Path == path);
        if (file is null) return (null, $"the change doesn't touch {path}");
        var added = file.Added;
        var wantCode = Code(code);
        if (wantCode.Length < MinCodeQuote) return (null, $"the code quote is {wantCode.Length} characters; quote at least {MinCodeQuote} of the line");
        if (!added.TryGetValue(line, out var text))
        {
            var near = added.Where(kv => Code(kv.Value).Contains(wantCode, StringComparison.Ordinal)).Select(kv => kv.Key).Order().ToList();
            return (null, near.Count > 0 ? $"line {line} of {path} isn't one the change adds; the quoted code is at added line {near[0]}" : $"line {line} of {path} isn't one the change adds");
        }
        if (!Code(text).Contains(wantCode, StringComparison.Ordinal))
        {
            var near = added.Where(kv => Code(kv.Value).Contains(wantCode, StringComparison.Ordinal)).Select(kv => kv.Key).Order().ToList();
            return (null, near.Count > 0 ? $"added line {line} doesn't hold the quoted code; added line {near[0]} does" : $"added line {line} doesn't hold the quoted code (it reads `{Clip(text.Trim())}`)");
        }
        return (new Finding(Flat(rule), from.Path, $"{path}:{line}", code.Trim(), why), null);
    }

    static string Flat(string text) => Regex.Replace(text.Trim(), @"\s+", " ");
    /// <summary>A rule as written in Markdown, matched without its emphasis and code marks.</summary>
    static string Squash(string s) => Code(s.Replace("`", "", StringComparison.Ordinal).Replace("*", "", StringComparison.Ordinal));
    static string Code(string s) => Regex.Replace(s.Trim(), @"\s+", " ");
    static string Clip(string s) => s.Length > 120 ? s[..120] + "…" : s;
}
