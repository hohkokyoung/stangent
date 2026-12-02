using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Spec.Pages;
using Stangent.Tickets.Skills;
using FixGit = Stangent.Tickets.Fix.Git;

namespace Stangent.Tickets.Review;

/// <summary>
/// D561 (1)–(3): the PR review's "what changed, before → after". Code knows which lines changed, not what that means for a
/// user or the business (D560), so an AI says it and code checks it (D18). <b>Code prepares</b> (<c>pr review --max-cost</c>):
/// the change from the merge base to the head, both sides numbered, split by folder as the rules check is (D542 (4)), with
/// what the code map knows about where it runs and who calls it. <b>An agent answers</b> each part
/// (<c>stangent-change-explainer</c>, read-only in a throwaway worktree of the head, run by
/// <c>plugin/scripts/pr-review-run.sh</c> before the rules check, under the same cap). <b>Code checks</b>
/// (<c>pr explain-check</c>): every item cites a line the change adds (head side) or removes (base side); an item citing none
/// is dropped and said; one retry per part. A later <c>pr review</c> of the same change shows the kept words. It points at
/// risk; it never says the code is right (D438), and nothing checks that the words are true: a senior still reads the code.
/// </summary>
public static partial class PrExplain
{
    public const string Agent = "stangent-change-explainer";
    /// <summary>D563 (2): v2, each risk rated by <c>impact</c> and <c>who</c> notices; v1 is kept for runs made before.</summary>
    public const string OutputSchema = "change-explainer-output.v3.json";
    /// <summary>The <c>stangent pr</c> command that checks this step's answers; the driver reads it from the step.</summary>
    public const string CheckCommand = "explain-check";
    /// <summary>Each part's call: at most this, never more than what's left of the cap. It reads a part of the change and a
    /// few files around it, as the fix loop's reviewer does (D443's $0.30).</summary>
    public const double PartUsd = 0.3;
    public const int MaxTurns = 20;
    const string Instructions = "change-explainer.md";
    const string StateFile = "state.json", ChangeFile = "change.diff", ContextFile = "context.json";
    const string InputFile = "input.md", OutputFile = "output.json", ResultFile = "result.json";

    public static string RunDir(string root) => Path.Combine(root, ".stangent", "pr", "explain");
    static string PartDir(string dir, int n) => Path.Combine(dir, $"part-{n}");
    static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    /// <summary>What the code map knows, in plain lines, for the explainer to read: where the change runs (flows by name) and
    /// who calls the changed code, not changed here (D561 (6): so it can say why a caller matters).</summary>
    public sealed record Context(IReadOnlyList<string> Runs, IReadOnlyList<string> Callers, IReadOnlyList<Rule>? Rules = null);

    /// <summary>D564 (3): one of the PM's rulings the change touches, as a rule to check it against: its id in the input (R1, …),
    /// the rule's words (the PM's own sentence, else the document's words the PM ruled on), how the PM ruled, where it is.</summary>
    public sealed record Rule(string Id, string Text, string Ruling, string? Doc, string? Section);

    // ---- the change, both sides -------------------------------------------------------------------------------------------

    /// <summary>One file of a unified diff, both sides: its head path (its base path when deleted), its base path when
    /// renamed, and each changed or context line with its number: <c>+</c> and context on the head side, <c>-</c> on the base
    /// side.</summary>
    public sealed record ChangedFile(string Path, string? OldPath, bool Deleted, string Text, List<(char Kind, int Line, string Text)> Lines)
    {
        public string BasePath => OldPath ?? Path;
        public Dictionary<int, string> Added => Side('+');
        public Dictionary<int, string> Removed => Side('-');
        Dictionary<int, string> Side(char kind)
        {
            var d = new Dictionary<int, string>();
            foreach (var l in Lines.Where(l => l.Kind == kind)) d.TryAdd(l.Line, l.Text);
            return d;
        }
    }

    /// <summary>Reads a git unified diff into its files. A file with no changed line (a pure rename, a binary) is left out:
    /// there's nothing to cite.</summary>
    public static List<ChangedFile> Parse(string diff)
    {
        var blocks = new List<StringBuilder>();
        foreach (var line in diff.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.StartsWith("diff --git ", StringComparison.Ordinal) || blocks.Count == 0) blocks.Add(new StringBuilder());
            blocks[^1].Append(line).Append('\n');
        }
        var files = new List<ChangedFile>();
        foreach (var b in blocks)
        {
            var text = b.ToString();
            string? oldPath = null, newPath = null;
            var sawOld = false;
            var inHunk = false;
            int o = 0, n = 0;
            var lines = new List<(char, int, string)>();
            foreach (var raw in text.Split('\n'))
            {
                if (raw.StartsWith("diff --git ", StringComparison.Ordinal)) continue;
                if (!inHunk && raw.StartsWith("--- ", StringComparison.Ordinal)) { oldPath = Side(raw[4..], "a/"); sawOld = true; continue; }
                if (!inHunk && sawOld && raw.StartsWith("+++ ", StringComparison.Ordinal)) { newPath = Side(raw[4..], "b/"); continue; }
                var hunk = HunkHeader().Match(raw);
                if (hunk.Success)
                {
                    o = int.Parse(hunk.Groups[1].Value, CultureInfo.InvariantCulture);
                    n = int.Parse(hunk.Groups[2].Value, CultureInfo.InvariantCulture);
                    inHunk = true;
                    continue;
                }
                if (!inHunk) continue;
                // An empty line in a hunk is an unchanged blank line whose leading space an editor stripped.
                if (raw.Length == 0) { lines.Add((' ', n++, "")); o++; continue; }
                switch (raw[0])
                {
                    case '+': lines.Add(('+', n++, raw[1..])); break;
                    case '-': lines.Add(('-', o++, raw[1..])); break;
                    case ' ': lines.Add((' ', n++, raw[1..])); o++; break;
                    case '\\': break;
                    default: inHunk = false; break;
                }
            }
            // The split's last empty line is an artefact of the text ending in a newline, not a blank context line.
            while (lines.Count > 0 && lines[^1] is (' ', _, "")) lines.RemoveAt(lines.Count - 1);
            if (newPath is null && oldPath is null) continue;
            if (!lines.Any(l => l.Item1 != ' ')) continue;
            var path = newPath ?? oldPath!;
            files.Add(new ChangedFile(path, oldPath is not null && newPath is not null && oldPath != newPath ? oldPath : null, newPath is null, text, lines));
        }
        return files;
    }

    static string? Side(string raw, string prefix)
    {
        var path = raw.Trim();
        if (path == "/dev/null") return null;
        if (path.Length > 1 && path[0] == '"' && path[^1] == '"') path = path[1..^1];   // git quotes unusual names
        return path.StartsWith(prefix, StringComparison.Ordinal) ? path[prefix.Length..] : path;
    }

    [GeneratedRegex(@"^@@ -(\d+)(?:,\d+)? \+(\d+)(?:,\d+)? @@")]
    private static partial Regex HunkHeader();

    // ---- pr review: the section, and preparing a run ----------------------------------------------------------------------

    /// <summary>
    /// The review's <c>explain</c> section. When a run for this exact change (base, head and diff) is done, its kept words; when
    /// one is under way, or this call prepares it, <paramref name="next"/> is the explainer's step for the driver.
    /// </summary>
    public static JsonObject Section(StangentRepo repo, string from, string? head, string? maxCost, Context context, out JsonObject? next)
    {
        next = null;
        var budget = PrStandards.Choose(repo.Config, maxCost);
        if (budget is null) return NotExplained("not explained: no cost limit set (--max-cost, or review.maxCost in stangent.yaml)");
        if (head is null) return NotExplained("not explained: the explainer reads a commit, so pass --head (the working tree isn't one)");
        AiPolicy.EnsureAllowed(repo.Config, "pr review --max-cost");
        var root = repo.Root;
        var diff = FixGit.Must(root, "diff", "--relative", "--no-color", "--no-ext-diff", from, head);
        // The contract is in the key (D563 (2)): a run made to another contract is prepared again, never folded as this one.
        // D564 (3): the rules given are in the key too, so a ruling made since prepares the run again.
        var key = CanonicalJson.Hash(string.Join('\0', [OutputSchema, from, head, diff, RulesJson(context.Rules ?? []).ToJsonString()]));
        var dir = RunDir(root);
        var state = PageRun.LoadJson(Path.Combine(dir, StateFile)) as JsonObject;
        if ((string?)state?["key"] != key)
        {
            var files = Parse(diff);
            var (parts, left) = PrStandards.Split([.. files.Select(f => new PrStandards.FileDiff(f.Path, f.Text, true))], SkillReview.MaxDiffChars);
            if (parts.Count == 0)
                return NotExplained(left.Count > 0 ? "not explained: every changed file is too big for one read" : "not explained: the change has no changed line", left);
            state = Prepare(root, dir, key, diff, from, head, budget, parts, left, context);
        }
        else Recap(root, dir, state!, budget);
        // Less than a cent left (the rules check counted): no step, since a call's budget floors at a cent (fresh check, D561).
        if ((bool?)state!["done"] != true && LeftUsd(dir, state) < 0.01) Close(dir, state, (int)state["current"]! - 1);
        if ((bool?)state["done"] == true) return Fold(dir, state);
        next = Step(repo, dir, state, (string?)state["step"] ?? "prepared");
        var section = Base(state, false);
        section["parts"] = state["parts"]!.AsArray().Count;
        section["why"] = $"being explained by AI (part {state["current"]} of {state["parts"]!.AsArray().Count}): plugin/scripts/pr-review-run.sh runs the explainer, then `stangent pr review` again shows its words";
        return section;
    }

    static JsonObject NotExplained(string why, List<(string File, string Why)>? left = null)
    {
        var o = new JsonObject { ["explained"] = false, ["why"] = why };
        if (left is { Count: > 0 }) o["notExplained"] = Left(left);
        return o;
    }

    static JsonArray Left(IEnumerable<(string File, string Why)> left) =>
        new([.. left.Select(l => (JsonNode)new JsonObject { ["file"] = l.File, ["why"] = l.Why })]);

    static JsonObject Prepare(string root, string dir, string key, string diff, string from, string head, PrStandards.Budget budget,
        List<List<PrStandards.FileDiff>> parts, List<(string File, string Why)> left, Context context)
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, ChangeFile), diff);
        Quotes.WriteAtomic(Path.Combine(dir, ContextFile), CanonicalJson.Serialize(new JsonObject
        {
            ["runs"] = new JsonArray([.. context.Runs.Select(r => (JsonNode)r)]),
            ["callers"] = new JsonArray([.. context.Callers.Select(c => (JsonNode)c)]),
            ["rules"] = RulesJson(context.Rules ?? []),
        }));
        var state = new JsonObject
        {
            ["key"] = key, ["from"] = from, ["head"] = head,
            ["capUsd"] = budget.TotalUsd, ["capChosen"] = budget.Chosen,
            ["parts"] = new JsonArray([.. parts.Select((p, i) => (JsonNode)new JsonObject
            {
                ["n"] = i + 1, ["files"] = new JsonArray([.. p.Select(f => (JsonNode)f.Path)]), ["chars"] = p.Sum(f => f.Text.Length), ["result"] = "waiting",
            })]),
            ["notExplained"] = Left(left),
            ["current"] = 1, ["done"] = false,
        };
        if (LeftUsd(dir, state) < 0.01) { Close(dir, state, 0); return state; }
        BeginPart(root, dir, state, 1);
        return state;
    }

    /// <summary>The same change with a cap chosen again: the run takes the new cap; parts the old cap left are taken up again
    /// when the new one leaves money for them (as the rules check, D557's fresh check).</summary>
    static void Recap(string root, string dir, JsonObject state, PrStandards.Budget budget)
    {
        if ((double?)state["capUsd"] == budget.TotalUsd && (string?)state["capChosen"] == budget.Chosen) return;
        state["capUsd"] = budget.TotalUsd;
        state["capChosen"] = budget.Chosen;
        var waiting = state["parts"]!.AsArray().OfType<JsonObject>().Where(p => (string?)p["result"] == "not-explained").ToList();
        if ((bool?)state["done"] == true && waiting.Count > 0 && LeftUsd(dir, state) >= 0.01)
        {
            var files = waiting.SelectMany(p => p["files"]!.AsArray().Select(f => (string)f!)).ToHashSet(StringComparer.Ordinal);
            var kept = state["notExplained"]!.AsArray().OfType<JsonObject>().Where(n => !files.Contains((string)n["file"]!)).Select(n => (JsonNode)n.DeepClone()).ToList();
            state["notExplained"] = new JsonArray([.. kept]);
            foreach (var p in waiting) p["result"] = "waiting";
            state["done"] = false;
            BeginPart(root, dir, state, (int)waiting[0]["n"]!);
            return;
        }
        Save(dir, state);
    }

    static void BeginPart(string root, string dir, JsonObject state, int n)
    {
        var part = Part(state, n);
        var all = Parse(File.ReadAllText(Path.Combine(dir, ChangeFile)));
        var files = part["files"]!.AsArray().Select(f => all.First(x => x.Path == (string)f!)).ToList();
        var pdir = PartDir(dir, n);
        if (Directory.Exists(pdir)) Directory.Delete(pdir, recursive: true);
        Directory.CreateDirectory(pdir);
        File.WriteAllText(Path.Combine(pdir, ChangeFile), string.Concat(files.Select(f => f.Text)));
        File.WriteAllText(Path.Combine(pdir, InputFile), Input(LoadContext(dir), files));
        var ps = new JsonObject
        {
            ["id"] = $"pr/explain/{n}", ["capUsd"] = Usage.Budget(Math.Min(PartUsd, LeftUsd(dir, state))),
            ["retryUsed"] = false, ["usage"] = Usage.None.ToJson(),
        };
        MoveStage(root, ps, "prepared", $"{files.Count} file(s), {files.Sum(f => f.Lines.Count(l => l.Kind != ' '))} changed lines");
        SavePart(pdir, ps);
        part["result"] = "prepared";
        state["current"] = n;
        state["step"] = "prepared";
        Save(dir, state);
    }

    static Context LoadContext(string dir) => PageRun.LoadJson(Path.Combine(dir, ContextFile)) is JsonObject c
        ? new Context([.. (c["runs"] as JsonArray ?? []).Select(x => (string)x!)], [.. (c["callers"] as JsonArray ?? []).Select(x => (string)x!)],
            [.. (c["rules"] as JsonArray ?? []).OfType<JsonObject>().Select(r => new Rule((string)r["id"]!, (string)r["text"]!, (string?)r["ruling"] ?? "", (string?)r["doc"], (string?)r["section"]))])
        : new Context([], []);

    static JsonArray RulesJson(IReadOnlyList<Rule> rules) => new([.. rules.Select(r => (JsonNode)new JsonObject
    {
        ["id"] = r.Id, ["text"] = r.Text, ["ruling"] = r.Ruling, ["doc"] = r.Doc, ["section"] = r.Section,
    })]);

    internal static string Input(Context context, List<ChangedFile> files)
    {
        var sb = new StringBuilder("# Instructions\n\n").Append(AiStep.Instructions(Instructions));
        sb.Append("\n# Where the change runs (from the code map)\n\n");
        if (context.Runs.Count == 0) sb.Append("The code map places the change on no known flow of the app.\n");
        foreach (var r in context.Runs) sb.Append("- ").Append(r).Append('\n');
        sb.Append("\n# What else calls the changed code (from the code map, not changed here)\n\n");
        if (context.Callers.Count == 0) sb.Append("Nothing found outside the change.\n");
        foreach (var c in context.Callers) sb.Append("- ").Append(c).Append('\n');
        sb.Append("\n# The PM's rules this change touches\n\n");
        if ((context.Rules ?? []).Count == 0) sb.Append("No ruling of the PM's touches this change: leave `rules` empty.\n");
        foreach (var r in context.Rules ?? [])
            sb.Append($"- **{r.Id}**{(r.Section is null ? "" : $" ({r.Section}{(r.Doc is null ? "" : $", {r.Doc}")})")}: \"{r.Text}\" ({r.Ruling})\n");
        sb.Append("\n# The change\n\nEach file's lines: `+` added, numbered on the head side; `-` removed, numbered on the base side; ` ` unchanged, numbered on the head side.\n\n");
        foreach (var f in files)
        {
            sb.Append($"## `{f.Path}`");
            if (f.Deleted) sb.Append(" (deleted)");
            else if (f.OldPath is { } old) sb.Append($" (renamed from `{old}`: cite its `-` lines as `{old}:N`)");
            sb.Append("\n\n```\n");
            foreach (var (kind, line, text) in f.Lines)
                sb.Append(kind).Append(' ').Append(line.ToString(CultureInfo.InvariantCulture).PadLeft(5)).Append("  ").Append(text).Append('\n');
            sb.Append("```\n\n");
        }
        sb.Append("# Output schema\n\n```json\n").Append(SchemaRegistry.EmbeddedText(OutputSchema).TrimEnd('\n')).Append("\n```\n");
        return sb.ToString();
    }

    static JsonObject Part(JsonObject state, int n) => state["parts"]!.AsArray().OfType<JsonObject>().Single(p => (int)p["n"]! == n);
    static void Save(string dir, JsonObject state) => Quotes.WriteAtomic(Path.Combine(dir, StateFile), CanonicalJson.Serialize(state));
    static void SavePart(string pdir, JsonObject ps) => Quotes.WriteAtomic(Path.Combine(pdir, StateFile), CanonicalJson.Serialize(ps));
    static JsonObject? LoadPart(string dir, int n) => PageRun.LoadJson(Path.Combine(PartDir(dir, n), StateFile)) as JsonObject;

    static void MoveStage(string root, JsonObject ps, string to, string reason) =>
        StateChanges.Apply(root, ps, StateKinds.PrExplainRun, (string)ps["id"]!, to, StateActor.Code("stangent pr review"), reason);

    // ---- money: one cap for the explanation and the rules check (D561 (3)) ------------------------------------------------

    static Usage PartUsage(string dir, int n) => LoadPart(dir, n) is { } s ? Usage.FromJson(s["usage"]) : Usage.None;

    static Usage Spent(string dir, JsonObject state) =>
        state["parts"]!.AsArray().OfType<JsonObject>().Select(p => PartUsage(dir, (int)p["n"]!)).Aggregate(Usage.None, (a, b) => a.Add(b));

    /// <summary>What the explanation of this change (<paramref name="from"/> to <paramref name="head"/>) has spent, for the
    /// rules check's share of the same cap; nothing when the run in <paramref name="prDir"/> is for another change.</summary>
    public static double SpentOn(string prDir, string from, string head)
    {
        var dir = Path.Combine(prDir, "explain");
        return PageRun.LoadJson(Path.Combine(dir, StateFile)) is JsonObject s && (string?)s["from"] == from && (string?)s["head"] == head
            ? Spent(dir, s).CostUsd : 0;
    }

    /// <summary>What's left of the cap, the rules check's spending on the same change counted; with <c>none</c>, no total.</summary>
    static double LeftUsd(string dir, JsonObject state) =>
        (double?)state["capUsd"] is { } cap
            ? cap - Spent(dir, state).CostUsd - PrStandards.SpentOn(Path.GetDirectoryName(dir)!, (string)state["from"]!, (string)state["head"]!)
            : double.MaxValue;

    /// <summary>The explainer's limits for the current part, as the rules reviewer's (<see cref="PrStandards.Limits"/>).</summary>
    static JsonObject Limits(StangentRepo repo, string dir, JsonObject state)
    {
        var root = Proof.ClaudeRules.Absolute(repo.Root);
        var n = (int)state["current"]!;
        var partLeft = ((double?)LoadPart(dir, n)?["capUsd"] ?? PartUsd) - PartUsage(dir, n).CostUsd;
        return new JsonObject
        {
            ["root"] = root,
            ["tools"] = "Read,Grep,Glob",
            ["allowedTools"] = new JsonArray($"Read({root}/**)"),
            ["disallowedTools"] = new JsonArray($"Read({root}/.stangent/**)", $"Read({root}/.git/**)"),
            ["permissionMode"] = "dontAsk",
            ["maxTurns"] = MaxTurns,
            ["maxBudgetUsd"] = Usage.Budget(Math.Min(partLeft, LeftUsd(dir, state))),
        };
    }

    /// <summary>The driver's next call: the explainer on the current part, in a worktree of the head; checked by
    /// <c>pr explain-check</c>.</summary>
    static JsonObject Step(StangentRepo repo, string dir, JsonObject state, string status)
    {
        var n = (int)state["current"]!;
        var pdir = PartDir(dir, n);
        var root = repo.Root;
        var prompt = $"Input: {Rel(root, Path.Combine(pdir, InputFile))}\nWrite your JSON to: {Rel(root, Path.Combine(pdir, OutputFile))}";
        if (status == "retry")
            prompt += $"\nYour previous attempt: {Rel(root, Path.Combine(pdir, "previous-" + OutputFile))}\nWhat to fix: {Rel(root, Path.Combine(pdir, "feedback.md"))}";
        var step = new RunStep(status, "review", Agent, prompt, Rel(root, Path.Combine(pdir, OutputFile)), Schema: OutputSchema);
        var next = (JsonObject)step.ToJson("pr review")["next"]!.DeepClone();
        next["check"] = CheckCommand;
        next["limits"] = Limits(repo, dir, state);
        next["commit"] = (string)state["head"]!;
        next["part"] = n;
        return next;
    }

    // ---- pr explain-check ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// <c>pr explain-check</c>: the current part's answer checked by code. Every change and risk cites at least one line the
    /// change adds or removes; a cite that isn't one is trimmed; an item left with none is dropped and said. One retry per
    /// part while money is left; then the next part, or the files left are named.
    /// </summary>
    public static JsonObject Check(StangentRepo repo, Usage? usage)
    {
        var root = repo.Root;
        var dir = RunDir(root);
        var state = PageRun.LoadJson(Path.Combine(dir, StateFile)) as JsonObject
            ?? throw new StangentException("not_prepared", "No PR explanation run: run `stangent pr review --base <ref> --head <ref> --max-cost <usd>` first.", ExitCodes.Usage);
        if ((bool?)state["done"] == true) return Done(dir, state);
        var n = (int)state["current"]!;
        var pdir = PartDir(dir, n);
        var ps = LoadPart(dir, n) ?? throw new StangentException("not_prepared", $"Part {n} of the explanation was never prepared: run `stangent pr review` again.", ExitCodes.Usage);
        var stage = (string?)ps["stage"];
        var summary = "";
        if (stage is "checked" or "failed")
        {
            // A second call for a part already checked (the run's own save lost in a crash) still cost money (fresh check, D561).
            ps["usage"] = Usage.FromJson(ps["usage"]).Add(usage ?? Usage.None).ToJson();
            SavePart(pdir, ps);
        }
        else
        {
            var outPath = Path.Combine(pdir, OutputFile);
            if (stage == "retry" && usage is null && !File.Exists(outPath))
                throw new StangentException("no_output", $"The retry has no answer yet ({Rel(root, outPath)}). Run the explainer with the retry's prompt, or pass --usage for a call that returned nothing.", ExitCodes.Usage);
            ps["usage"] = Usage.FromJson(ps["usage"]).Add(usage ?? Usage.None).ToJson();
            SavePart(pdir, ps);

            var errors = new List<string>();
            var output = PageChecks.Parse(File.Exists(outPath) ? File.ReadAllText(outPath) : "", errors) as JsonObject;
            if (errors.Count == 0 && output is null) errors.Add("The output isn't a JSON object.");
            if (errors.Count == 0) errors.AddRange(SchemaRegistry.Embedded.ValidateDeep(OutputSchema, output!.ToJsonString()).Select(e => $"Schema: {e}"));
            if (output is null && (!File.Exists(outPath) || new FileInfo(outPath).Length == 0))
                errors.Insert(0, "You returned no answer (most likely you ran out of turns or budget). This time, answer sooner.");

            var problems = new List<string>(errors);
            var notes = new List<string>();
            var dropped = new List<string>();
            var changes = new JsonArray();
            var risks = new JsonArray();
            var rules = new JsonArray();
            if (errors.Count == 0)
            {
                var changed = Changed(Parse(File.ReadAllText(Path.Combine(pdir, ChangeFile))));
                var i = 0;
                foreach (var c in output!["changes"]!.AsArray().OfType<JsonObject>())
                {
                    i++;
                    var (cites, bad) = Cites(c["cites"]!.AsArray(), changed);
                    notes.AddRange(bad.Select(b => $"change {i}: {b}"));
                    if (cites.Count == 0)
                    {
                        problems.Add($"change {i} cites no line the change adds or removes: {string.Join(", ", bad)}");
                        dropped.Add($"change {i} (\"{Clip(Flat((string)c["after"]!))}\"): cites no line the change adds or removes");
                        continue;
                    }
                    changes.Add(new JsonObject { ["before"] = Flat((string)c["before"]!), ["after"] = Flat((string)c["after"]!), ["cites"] = cites });
                }
                i = 0;
                foreach (var r in output["risks"]!.AsArray().OfType<JsonObject>())
                {
                    i++;
                    var (cites, bad) = Cites(r["cites"]!.AsArray(), changed);
                    notes.AddRange(bad.Select(b => $"risk {i}: {b}"));
                    if (cites.Count == 0)
                    {
                        problems.Add($"risk {i} cites no line the change adds or removes: {string.Join(", ", bad)}");
                        dropped.Add($"risk {i} (\"{Clip(Flat((string)r["text"]!))}\"): cites no line the change adds or removes");
                        continue;
                    }
                    risks.Add(new JsonObject
                    {
                        ["text"] = Flat((string)r["text"]!), ["impact"] = (string)r["impact"]!, ["who"] = Flat((string)r["who"]!), ["cites"] = cites,
                    });
                }
                // D564 (3): a rule it goes against names a rule it was given and quotes it word for word (as D557's rules
                // check), on a changed line.
                var given = (LoadContext(dir).Rules ?? []).ToDictionary(x => x.Id, StringComparer.Ordinal);
                i = 0;
                foreach (var r in output["rules"]?.AsArray().OfType<JsonObject>() ?? [])
                {
                    i++;
                    var id = (string)r["rule"]!;
                    var quote = Flat((string)r["quote"]!);
                    var label = $"rule {i} (\"{Clip(quote)}\")";
                    if (!given.TryGetValue(id, out var rule))
                    {
                        problems.Add($"rule {i} names {id}, which isn't one of the rules given ({(given.Count == 0 ? "none were" : string.Join(", ", given.Keys))})");
                        dropped.Add($"{label}: names {id}, a rule it wasn't given");
                        continue;
                    }
                    // Whole words, at least three (fresh check: "the", or "ever" inside "never", passed as a quote).
                    if (Words(quote).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 3)
                    {
                        problems.Add($"rule {i} quotes \"{Clip(quote)}\": quote at least three words of {id}, the part the change goes against");
                        dropped.Add($"{label}: fewer than three words of {id}");
                        continue;
                    }
                    if (!Regex.IsMatch(Words(rule.Text), $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(Words(quote))}(?![\p{{L}}\p{{N}}])"))
                    {
                        problems.Add($"rule {i} quotes \"{Clip(quote)}\", which isn't word for word in {id}: copy its words exactly");
                        dropped.Add($"{label}: not word for word in {id}");
                        continue;
                    }
                    var (cites, bad) = Cites(r["cites"]!.AsArray(), changed);
                    notes.AddRange(bad.Select(b => $"rule {i}: {b}"));
                    if (cites.Count == 0)
                    {
                        problems.Add($"rule {i} cites no line the change adds or removes: {string.Join(", ", bad)}");
                        dropped.Add($"{label}: cites no line the change adds or removes");
                        continue;
                    }
                    rules.Add(new JsonObject
                    {
                        ["id"] = id, ["rule"] = rule.Text, ["quote"] = quote, ["text"] = Flat((string)r["text"]!),
                        ["ruling"] = rule.Ruling, ["doc"] = rule.Doc, ["section"] = rule.Section, ["cites"] = cites,
                    });
                }
            }

            // A retry only while money is left for it (as the rules check, D557's fresh check).
            if (problems.Count > 0 && (bool?)ps["retryUsed"] != true && LeftUsd(dir, state) >= 0.01)
            {
                ps["retryUsed"] = true;
                MoveStage(root, ps, "retry", "the code check failed");
                SavePart(pdir, ps);
                var sb = new StringBuilder("# The code check failed\n\nWrite the whole answer again, fixing every problem below (items that passed may stay as they were; drop one you can't tie to a changed line). After one more check, an item that still cites no changed line is dropped:\n\n");
                foreach (var e in problems.Concat(notes).Take(40)) sb.Append($"- {e}\n");
                File.WriteAllText(Path.Combine(pdir, "feedback.md"), sb.ToString());
                var previous = Path.Combine(pdir, "previous-" + OutputFile);
                if (File.Exists(outPath)) File.Move(outPath, previous, overwrite: true); else File.WriteAllText(previous, "(no output)");
                state["step"] = "retry";
                Save(dir, state);
                return new JsonObject
                {
                    ["run"] = "retry", ["part"] = n,
                    ["problems"] = new JsonArray([.. problems.Select(p => (JsonNode)p)]),
                    ["summary"] = $"{problems.Count} problem(s); the explainer gets one retry.",
                    ["next"] = Step(repo, dir, state, "retry"),
                };
            }

            // An answer that never parsed fails the part; one whose items were all dropped is checked with none kept.
            stage = errors.Count > 0 ? "failed" : "checked";
            Quotes.WriteAtomic(Path.Combine(pdir, ResultFile), CanonicalJson.Serialize(new JsonObject
            {
                ["run"] = stage, ["changes"] = changes, ["risks"] = risks, ["rules"] = rules,
                ["dropped"] = new JsonArray([.. dropped.Select(d => (JsonNode)d)]),
            }));
            MoveStage(root, ps, stage, stage == "failed" ? "no usable answer" : $"{changes.Count} change(s) and {risks.Count} risk(s) kept, {dropped.Count} dropped");
            SavePart(pdir, ps);
            summary = stage == "failed" ? "The explainer gave no usable answer." : $"{changes.Count} change(s), {risks.Count} worth checking, {dropped.Count} dropped by the code check.";
        }
        Part(state, n)["result"] = stage;
        var parts = state["parts"]!.AsArray().OfType<JsonObject>().ToList();
        var after = parts.FirstOrDefault(p => (int)p["n"]! > n);
        if (after is not null && LeftUsd(dir, state) >= 0.01)
        {
            BeginPart(root, dir, state, (int)after["n"]!);
            return new JsonObject
            {
                ["run"] = "prepared", ["part"] = n, ["partResult"] = stage,
                ["summary"] = $"Part {n} {stage}: {summary} Next, part {after["n"]} of {parts.Count}.",
                ["next"] = Step(repo, dir, state, "prepared"),
            };
        }
        Close(dir, state, n);
        return Done(dir, state);
    }

    /// <summary>The run ends after part <paramref name="n"/>: the parts after it are named as not explained, the cap spent.</summary>
    static void Close(string dir, JsonObject state, int n)
    {
        foreach (var p in state["parts"]!.AsArray().OfType<JsonObject>().Where(p => (int)p["n"]! > n && (string?)p["result"] is not ("checked" or "failed")))
        {
            p["result"] = "not-explained";
            foreach (var f in p["files"]!.AsArray())
                state["notExplained"]!.AsArray().Add(new JsonObject { ["file"] = (string)f!, ["why"] = $"the cap (${state["capUsd"]}) ran out before its part" });
        }
        state["done"] = true;
        state["step"] = "done";
        Save(dir, state);
    }

    /// <summary><c>pr explain-check --usage F --record-only</c>: the cost of a call the driver stopped after, added to the
    /// current part with no check, so a later run knows what was spent.</summary>
    public static JsonObject Record(StangentRepo repo, Usage usage)
    {
        var dir = RunDir(repo.Root);
        var state = PageRun.LoadJson(Path.Combine(dir, StateFile)) as JsonObject
            ?? throw new StangentException("not_prepared", "No PR explanation run to record a cost against.", ExitCodes.Usage);
        var n = (int)state["current"]!;
        if (LoadPart(dir, n) is { } ps)
        {
            ps["usage"] = Usage.FromJson(ps["usage"]).Add(usage).ToJson();
            SavePart(PartDir(dir, n), ps);
        }
        return new JsonObject { ["run"] = "recorded", ["costUsd"] = usage.CostUsd, ["summary"] = $"${usage.CostUsd.ToString(CultureInfo.InvariantCulture)} recorded against part {n} of the explanation, unchecked." };
    }

    static JsonObject Done(string dir, JsonObject state)
    {
        var (changes, risks, _) = Kept(dir, state);
        // The whole run: checked when any part was, failed when none gave a usable answer.
        var any = state["parts"]!.AsArray().OfType<JsonObject>().Any(p => (string?)p["result"] == "checked");
        return new JsonObject
        {
            ["run"] = any ? "checked" : "failed", ["changes"] = changes.Count, ["risks"] = risks.Count,
            ["summary"] = Words(dir, state), ["next"] = new JsonObject { ["action"] = "none" },
        };
    }

    // ---- the code check ---------------------------------------------------------------------------------------------------

    /// <summary>Every <c>path:line</c> the change adds (head side) or removes (base side).</summary>
    static HashSet<string> Changed(List<ChangedFile> files)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in files)
        {
            foreach (var l in f.Added.Keys) set.Add($"{f.Path}:{l}");
            foreach (var l in f.Removed.Keys) set.Add($"{f.BasePath}:{l}");
        }
        return set;
    }

    /// <summary>An item's cites split into the changed lines it names (each once, its path as the change writes it) and the
    /// ones that aren't, each with why.</summary>
    static (JsonArray Kept, List<string> Bad) Cites(JsonArray cites, HashSet<string> changed)
    {
        var kept = new List<string>();
        var bad = new List<string>();
        foreach (var raw in cites.Select(c => (string)c!))
        {
            var colon = raw.LastIndexOf(':');
            if (colon <= 0 || !int.TryParse(raw[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var line)) { bad.Add($"`{raw}` is not path:line"); continue; }
            var path = raw[..colon].Replace('\\', '/').TrimStart('/');
            if (path.StartsWith("./", StringComparison.Ordinal)) path = path[2..];
            var at = $"{path}:{line}";
            if (changed.Contains(at)) { if (!kept.Contains(at)) kept.Add(at); }
            else bad.Add($"`{raw}` is not a line the change adds or removes");
        }
        return (new JsonArray([.. kept.Select(k => (JsonNode)k)]), bad);
    }

    static string Flat(string text) => Regex.Replace(text.Trim(), @"\s+", " ");

    /// <summary>Text compared word for word: spacing and curly quotes made plain, nothing else (case and words kept).</summary>
    static string Words(string text) => Flat(text.Replace('\u2018', '\'').Replace('\u2019', '\'').Replace('\u201C', '"').Replace('\u201D', '"'));
    static string Clip(string s) => s.Length > 80 ? s[..80] + "…" : s;

    // ---- folding the run into the review ----------------------------------------------------------------------------------

    static List<JsonObject> KeptRules(string dir, JsonObject state) =>
        [.. Results(dir, state).SelectMany(r => r["rules"]?.AsArray().OfType<JsonObject>() ?? [])];

    static List<JsonObject> Results(string dir, JsonObject state) => [.. state["parts"]!.AsArray().OfType<JsonObject>()
        .Select(p => PageRun.LoadJson(Path.Combine(PartDir(dir, (int)p["n"]!), ResultFile)) as JsonObject).OfType<JsonObject>()];

    static (List<JsonObject> Changes, List<JsonObject> Risks, List<string> Dropped) Kept(string dir, JsonObject state)
    {
        var results = Results(dir, state);
        return ([.. results.SelectMany(r => r["changes"]!.AsArray().OfType<JsonObject>())],
            [.. results.SelectMany(r => r["risks"]!.AsArray().OfType<JsonObject>())],
            [.. results.SelectMany(r => r["dropped"]!.AsArray().Select(d => (string)d!))]);
    }

    static JsonObject Base(JsonObject state, bool done) => new()
    {
        ["explained"] = done,
        ["cap"] = (double?)state["capUsd"] is { } c ? c : "none",
    };

    static JsonArray NotExplainedFiles(JsonObject state)
    {
        var list = state["notExplained"]!.DeepClone().AsArray();
        foreach (var p in state["parts"]!.AsArray().OfType<JsonObject>().Where(p => (string?)p["result"] == "failed"))
            foreach (var f in p["files"]!.AsArray())
                list.Add(new JsonObject { ["file"] = (string)f!, ["why"] = "the explainer gave no usable answer for its part" });
        return list;
    }

    static JsonObject Fold(string dir, JsonObject state)
    {
        var (changes, risks, dropped) = Kept(dir, state);
        var parts = state["parts"]!.AsArray().OfType<JsonObject>().ToList();
        var section = Base(state, parts.Any(p => (string?)p["result"] == "checked"));
        section["by"] = "AI";
        section["changes"] = new JsonArray([.. changes.Select(c => (JsonNode)c.DeepClone())]);
        section["risks"] = new JsonArray([.. risks.Select(r => (JsonNode)r.DeepClone())]);
        section["rules"] = new JsonArray([.. KeptRules(dir, state).Select(r => (JsonNode)r.DeepClone())]);
        section["dropped"] = new JsonArray([.. dropped.Select(d => (JsonNode)d)]);
        section["notExplained"] = NotExplainedFiles(state);
        section["parts"] = parts.Count;
        section["costUsd"] = Math.Round(Spent(dir, state).CostUsd, 4);
        section["why"] = Words(dir, state);
        return section;
    }

    static string Words(string dir, JsonObject state)
    {
        var parts = state["parts"]!.AsArray().OfType<JsonObject>().ToList();
        var (changes, risks, dropped) = Kept(dir, state);
        var left = NotExplainedFiles(state).OfType<JsonObject>().ToList();
        if (!parts.Any(p => (string?)p["result"] == "checked"))
            return parts.Any(p => (string?)p["result"] == "failed")
                ? $"not explained: the explainer gave no usable answer ({left.Count} file(s) not explained)"
                : $"not explained: the cap (${state["capUsd"]}) ran out before any part was explained ({left.Count} file(s) not explained)";
        var against = KeptRules(dir, state).Count;
        var sb = new StringBuilder($"Explained by AI: {changes.Count} change(s) and {risks.Count} thing(s) worth checking{(against > 0 ? $", {against} PM rule(s) it seems to go against" : "")}, every sentence tied to a changed line");
        // Fresh check: a rule is also dropped for its quote, so the reason isn't always a missing changed line.
        if (dropped.Count > 0) sb.Append($"; {dropped.Count} dropped by the code check");
        if (left.Count > 0) sb.Append($"; {left.Count} file(s) not explained: {string.Join(", ", left.Select(n => $"`{n["file"]}` ({n["why"]})"))}");
        // D564 (1): no cost in the review's words; it stays in the JSON (`costUsd`).
        if (parts.Count > 1) sb.Append($" ({parts.Count} parts by folder)");
        return sb.ToString();
    }
}
