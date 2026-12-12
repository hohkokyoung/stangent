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
    internal const string StateFile = "state.json", ChangeFile = "change.diff", ContextFile = "context.json";
    internal const string InputFile = "input.md", OutputFile = "output.json", ResultFile = "result.json";

    /// <summary>
    /// D574: one AI step over the change, run the same way (parts by folder, one retry each, the one cap, the CLI prepares and
    /// checks): the explainer (D561); the blind second reader, given the same input and never the explainer's answer, writing
    /// only risks; the "prove it" checker, given the risks the two disagree on. <paramref name="Flag"/> is the section's
    /// done field, <paramref name="Not"/> how its words say it didn't run, <paramref name="Doing"/> how they say it's under way.
    /// </summary>
    public sealed record Role(string Name, string Agent, string OutputSchema, string CheckCommand, string Instructions, string Kind,
        string Flag, string Not, string Doing, string Who);

    public static readonly Role Explainer = new("explain", Agent, OutputSchema, CheckCommand, "change-explainer.md", StateKinds.PrExplainRun,
        "explained", "not explained", "being explained by AI", "the explainer");
    public static readonly Role Reader = new("read", "stangent-risk-reader", "risk-reader-output.v1.json", "read-check", "risk-reader.md", StateKinds.PrReadRun,
        "read", "no second reading", "being read by a second AI reader", "the second reader");
    public static readonly Role Prover = new("prove", "stangent-risk-prover", "risk-prover-output.v1.json", "prove-check", "risk-prover.md", StateKinds.PrProveRun,
        "checked", "not checked", "being checked by AI", "the checker");
    static readonly Role[] Roles = [Explainer, Reader, Prover];

    /// <summary>The role whose check command is <paramref name="check"/> (<c>explain-check</c>, <c>read-check</c>, <c>prove-check</c>).</summary>
    public static Role ByCheck(string check) => Roles.Single(r => r.CheckCommand == check);

    public static string RunDir(string root) => RunDir(root, Explainer);
    public static string RunDir(string root, Role role) => Path.Combine(root, ".stangent", "pr", role.Name);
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

    /// <summary>D574: one risk the two readers disagree on, for the checker: its id (P1, …), its words and the lines it cites.
    /// Never who named it or how it was rated: the checker gives its own.</summary>
    public sealed record Disputed(string Id, string Text, IReadOnlyList<string> Cites);

    /// <summary>
    /// The review's <c>explain</c> section. When a run for this exact change (base, head and diff) is done, its kept words; when
    /// one is under way, or this call prepares it, <paramref name="next"/> is the explainer's step for the driver.
    /// </summary>
    public static JsonObject Section(StangentRepo repo, string from, string? head, string? maxCost, Context context, out JsonObject? next) =>
        Section(Explainer, repo, from, head, maxCost, context, null, out next);

    /// <summary>D574 (1): the blind second reader's section, on the same input as the explainer's; called once the explanation
    /// is done.</summary>
    public static JsonObject Read(StangentRepo repo, string from, string head, string? maxCost, Context context, out JsonObject? next) =>
        Section(Reader, repo, from, head, maxCost, context, null, out next);

    /// <summary>D574 (3): the "prove it" check of the risks the two readers disagree on; called once the second reading is done.</summary>
    public static JsonObject Prove(StangentRepo repo, string from, string head, string? maxCost, Context context, IReadOnlyList<Disputed> disputed, out JsonObject? next) =>
        Section(Prover, repo, from, head, maxCost, context, disputed, out next);

    static JsonObject Section(Role role, StangentRepo repo, string from, string? head, string? maxCost, Context context, IReadOnlyList<Disputed>? disputed, out JsonObject? next)
    {
        next = null;
        var budget = PrStandards.Choose(repo.Config, maxCost);
        if (budget is null) return NotDone(role, $"{role.Not}: {PrStandards.NoCapWhy(maxCost)}");
        if (head is null) return NotDone(role, $"{role.Not}: {role.Who} reads a commit, so pass --head (the working tree isn't one)");
        AiPolicy.EnsureAllowed(repo.Config, "pr review --max-cost");
        var root = repo.Root;
        var diff = FixGit.Must(root, "diff", "--relative", "--no-color", "--no-ext-diff", from, head);
        // The contract is in the key (D563 (2)): a run made to another contract is prepared again, never folded as this one.
        // D564 (3): the rules given are in the key too, so a ruling made since prepares the run again. D574: so are the risks
        // given to the checker.
        var key = CanonicalJson.Hash(string.Join('\0', [role.OutputSchema, from, head, diff, RulesJson(context.Rules ?? []).ToJsonString(), DisputedJson(disputed ?? []).ToJsonString()]));
        var dir = RunDir(root, role);
        var state = PageRun.LoadJson(Path.Combine(dir, StateFile)) as JsonObject;
        if ((string?)state?["key"] != key)
        {
            var files = Parse(diff);
            // The checker reads the files its risks cite; each risk goes to the part holding the file of its first cite.
            if (disputed is not null)
            {
                var cited = disputed.SelectMany(d => d.Cites).Select(c => c[..c.LastIndexOf(':')]).ToHashSet(StringComparer.Ordinal);
                files = [.. files.Where(f => cited.Contains(f.Path) || cited.Contains(f.BasePath))];
            }
            var (parts, left) = PrStandards.Split([.. files.Select(f => new PrStandards.FileDiff(f.Path, f.Text, true))], SkillReview.MaxDiffChars);
            if (parts.Count == 0)
                return NotDone(role, left.Count > 0 ? $"{role.Not}: every changed file is too big for one read" : $"{role.Not}: the change has no changed line", left);
            var risks = disputed is null ? null : Assign(disputed, parts, files);
            // Fresh check: a run prepared again for the same change (new disputed risks, a new ruling) keeps what it spent.
            var carried = state is not null && (string?)state["from"] == from && (string?)state["head"] == head ? Spent(dir, state).CostUsd : 0;
            state = Prepare(role, root, dir, key, diff, from, head, budget, parts, left, context, disputed, risks, carried);
        }
        else Recap(role, root, dir, state!, budget);
        // Less than a cent left (the rules check counted): no step, since a call's budget floors at a cent (fresh check, D561).
        if ((bool?)state!["done"] != true && LeftUsd(role, dir, state) < 0.01) Close(dir, state, (int)state["current"]! - 1);
        if ((bool?)state["done"] == true) return Fold(role, dir, state);
        next = Step(role, repo, dir, state, (string?)state["step"] ?? "prepared");
        var section = Base(role, state, false);
        section["parts"] = state["parts"]!.AsArray().Count;
        section["why"] = $"{role.Doing} (part {state["current"]} of {state["parts"]!.AsArray().Count}): plugin/scripts/pr-review-run.sh runs {role.Who}, then `stangent pr review` again shows its words";
        return section;
    }

    /// <summary>Each disputed risk's part: the one holding the file of its first cite that has a part.</summary>
    static List<List<string>> Assign(IReadOnlyList<Disputed> disputed, List<List<PrStandards.FileDiff>> parts, List<ChangedFile> files)
    {
        var partOf = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < parts.Count; i++)
            foreach (var f in parts[i])
                foreach (var c in files.Where(x => x.Path == f.Path)) { partOf.TryAdd(c.Path, i); partOf.TryAdd(c.BasePath, i); }
        var risks = parts.Select(_ => new List<string>()).ToList();
        foreach (var d in disputed)
            if (d.Cites.Select(c => c[..c.LastIndexOf(':')]).FirstOrDefault(partOf.ContainsKey) is { } file) risks[partOf[file]].Add(d.Id);
        return risks;
    }

    static JsonObject NotDone(Role role, string why, List<(string File, string Why)>? left = null)
    {
        var o = new JsonObject { [role.Flag] = false, ["why"] = why };
        if (left is { Count: > 0 }) o[NotKey(role)] = Left(left);
        return o;
    }

    /// <summary>The section's list of files the step never read: <c>notExplained</c>, <c>notRead</c>, <c>notChecked</c>.</summary>
    static string NotKey(Role role) => role == Explainer ? "notExplained" : role == Reader ? "notRead" : "notChecked";

    static JsonArray Left(IEnumerable<(string File, string Why)> left) =>
        new([.. left.Select(l => (JsonNode)new JsonObject { ["file"] = l.File, ["why"] = l.Why })]);

    static JsonObject Prepare(Role role, string root, string dir, string key, string diff, string from, string head, PrStandards.Budget budget,
        List<List<PrStandards.FileDiff>> parts, List<(string File, string Why)> left, Context context, IReadOnlyList<Disputed>? disputed, List<List<string>>? risks, double carried = 0)
    {
        Stangent.Core.RunShelf.Clear(dir);   // AU.2: an earlier run is kept under .stangent/runs/
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, ChangeFile), diff);
        Quotes.WriteAtomic(Path.Combine(dir, ContextFile), CanonicalJson.Serialize(new JsonObject
        {
            ["runs"] = new JsonArray([.. context.Runs.Select(r => (JsonNode)r)]),
            ["callers"] = new JsonArray([.. context.Callers.Select(c => (JsonNode)c)]),
            ["rules"] = RulesJson(context.Rules ?? []),
            ["disputed"] = DisputedJson(disputed ?? []),
        }));
        var list = new JsonArray();
        for (var i = 0; i < parts.Count; i++)
        {
            // A checker's part none of whose risks it holds is left out: there's nothing to ask about its files.
            if (risks is not null && risks[i].Count == 0) continue;
            var part = new JsonObject
            {
                ["n"] = list.Count + 1, ["files"] = new JsonArray([.. parts[i].Select(f => (JsonNode)f.Path)]), ["chars"] = parts[i].Sum(f => f.Text.Length), ["result"] = "waiting",
            };
            if (risks is not null) part["risks"] = new JsonArray([.. risks[i].Select(r => (JsonNode)r)]);
            list.Add(part);
        }
        var state = new JsonObject
        {
            ["key"] = key, ["from"] = from, ["head"] = head,
            ["capUsd"] = budget.TotalUsd, ["capChosen"] = budget.Chosen,
            ["parts"] = list,
            ["notExplained"] = Left(left),
            ["current"] = 1, ["done"] = false,
        };
        if (carried > 0) state["carriedUsd"] = carried;
        if (list.Count == 0 || LeftUsd(role, dir, state) < 0.01) { Close(dir, state, 0); return state; }
        BeginPart(role, root, dir, state, 1);
        return state;
    }

    /// <summary>The same change with a cap chosen again: the run takes the new cap; parts the old cap left are taken up again
    /// when the new one leaves money for them (as the rules check, D557's fresh check).</summary>
    static void Recap(Role role, string root, string dir, JsonObject state, PrStandards.Budget budget)
    {
        if ((double?)state["capUsd"] == budget.TotalUsd && (string?)state["capChosen"] == budget.Chosen) return;
        state["capUsd"] = budget.TotalUsd;
        state["capChosen"] = budget.Chosen;
        var waiting = state["parts"]!.AsArray().OfType<JsonObject>().Where(p => (string?)p["result"] == "not-explained").ToList();
        if ((bool?)state["done"] == true && waiting.Count > 0 && LeftUsd(role, dir, state) >= 0.01)
        {
            var files = waiting.SelectMany(p => p["files"]!.AsArray().Select(f => (string)f!)).ToHashSet(StringComparer.Ordinal);
            var kept = state["notExplained"]!.AsArray().OfType<JsonObject>().Where(n => !files.Contains((string)n["file"]!)).Select(n => (JsonNode)n.DeepClone()).ToList();
            state["notExplained"] = new JsonArray([.. kept]);
            foreach (var p in waiting) p["result"] = "waiting";
            state["done"] = false;
            BeginPart(role, root, dir, state, (int)waiting[0]["n"]!);
            return;
        }
        Save(dir, state);
    }

    static void BeginPart(Role role, string root, string dir, JsonObject state, int n)
    {
        var part = Part(state, n);
        var all = Parse(File.ReadAllText(Path.Combine(dir, ChangeFile)));
        var files = part["files"]!.AsArray().Select(f => all.First(x => x.Path == (string)f!)).ToList();
        var context = LoadContext(dir);
        // The checker's part: its risks, and every file they cite, so a risk citing two folders sees both.
        List<Disputed>? risks = null;
        if (part["risks"] is JsonArray ids)
        {
            var mine = ids.Select(i => (string)i!).ToHashSet(StringComparer.Ordinal);
            risks = [.. LoadDisputed(dir).Where(d => mine.Contains(d.Id))];
            var cited = risks.SelectMany(d => d.Cites).Select(c => c[..c.LastIndexOf(':')]).ToHashSet(StringComparer.Ordinal);
            files.AddRange(all.Where(f => !files.Contains(f) && (cited.Contains(f.Path) || cited.Contains(f.BasePath))));
        }
        var pdir = PartDir(dir, n);
        Stangent.Core.RunShelf.Clear(pdir);   // AU.2: an earlier run is kept under .stangent/runs/
        Directory.CreateDirectory(pdir);
        File.WriteAllText(Path.Combine(pdir, ChangeFile), string.Concat(files.Select(f => f.Text)));
        File.WriteAllText(Path.Combine(pdir, InputFile), risks is null ? Input(role, context, files) : ProveInput(context, risks, files));
        var ps = new JsonObject
        {
            ["id"] = $"pr/{role.Name}/{n}", ["capUsd"] = Usage.Budget(Math.Min(PartUsd, LeftUsd(role, dir, state))),
            ["retryUsed"] = false, ["usage"] = Usage.None.ToJson(),
        };
        MoveStage(role, root, ps, "prepared", risks is null
            ? $"{files.Count} file(s), {files.Sum(f => f.Lines.Count(l => l.Kind != ' '))} changed lines"
            : $"{risks.Count} risk(s) to check over {files.Count} file(s)");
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

    static List<Disputed> LoadDisputed(string dir) => PageRun.LoadJson(Path.Combine(dir, ContextFile)) is JsonObject c
        ? [.. (c["disputed"] as JsonArray ?? []).OfType<JsonObject>().Select(d => new Disputed((string)d["id"]!, (string)d["text"]!, [.. d["cites"]!.AsArray().Select(x => (string)x!)]))]
        : [];

    static JsonArray RulesJson(IReadOnlyList<Rule> rules) => new([.. rules.Select(r => (JsonNode)new JsonObject
    {
        ["id"] = r.Id, ["text"] = r.Text, ["ruling"] = r.Ruling, ["doc"] = r.Doc, ["section"] = r.Section,
    })]);

    static JsonArray DisputedJson(IReadOnlyList<Disputed> disputed) => new([.. disputed.Select(d => (JsonNode)new JsonObject
    {
        ["id"] = d.Id, ["text"] = d.Text, ["cites"] = new JsonArray([.. d.Cites.Select(c => (JsonNode)c)]),
    })]);

    internal static string Input(Context context, List<ChangedFile> files) => Input(Explainer, context, files);

    internal static string Input(Role role, Context context, List<ChangedFile> files)
    {
        var sb = new StringBuilder("# Instructions\n\n").Append(AiStep.Instructions(role.Instructions));
        sb.Append("\n# Where the change runs (from the code map)\n\n");
        if (context.Runs.Count == 0) sb.Append("The code map places the change on no known flow of the app.\n");
        foreach (var r in context.Runs) sb.Append("- ").Append(r).Append('\n');
        Callers(sb, context);
        sb.Append("\n# The PM's rules this change touches\n\n");
        if ((context.Rules ?? []).Count == 0) sb.Append(role == Explainer ? "No ruling of the PM's touches this change: leave `rules` empty.\n" : "No ruling of the PM's touches this change.\n");
        RulesList(sb, context);
        return Change(sb, files, role.OutputSchema);
    }

    /// <summary>D574 (3): the checker's input: the risks to check (words and lines only, never who named them or how they were
    /// rated), the callers, the PM's rules, the files the risks cite, both sides numbered.</summary>
    static string ProveInput(Context context, List<Disputed> risks, List<ChangedFile> files)
    {
        var sb = new StringBuilder("# Instructions\n\n").Append(AiStep.Instructions(Prover.Instructions));
        sb.Append("\n# The risks to check\n\n");
        foreach (var d in risks) sb.Append($"- **{d.Id}**: \"{d.Text}\" (cites {string.Join(", ", d.Cites.Select(c => $"`{c}`"))})\n");
        Callers(sb, context);
        sb.Append("\n# The PM's rules this change touches\n\n");
        if ((context.Rules ?? []).Count == 0) sb.Append("No ruling of the PM's touches this change.\n");
        RulesList(sb, context);
        return Change(sb, files, Prover.OutputSchema);
    }

    static void Callers(StringBuilder sb, Context context)
    {
        sb.Append("\n# What else calls the changed code (from the code map, not changed here)\n\n");
        if (context.Callers.Count == 0) sb.Append("Nothing found outside the change.\n");
        foreach (var c in context.Callers) sb.Append("- ").Append(c).Append('\n');
    }

    static void RulesList(StringBuilder sb, Context context)
    {
        foreach (var r in context.Rules ?? [])
            sb.Append($"- **{r.Id}**{(r.Section is null ? "" : $" ({r.Section}{(r.Doc is null ? "" : $", {r.Doc}")})")}: \"{r.Text}\" ({r.Ruling})\n");
    }

    internal static string Change(StringBuilder sb, List<ChangedFile> files, string schema)
    {
        sb.Append("\n# The change\n\nEach file's lines: `+` added, numbered on the head side; `-` removed, numbered on the base side; ` ` unchanged, numbered on the head side.\n\n");
        Files(sb, files);
        sb.Append("# Output schema\n\n```json\n").Append(SchemaRegistry.EmbeddedText(schema).TrimEnd('\n')).Append("\n```\n");
        return sb.ToString();
    }

    /// <summary>Each file's lines, numbered: <c>+</c> on the head side, <c>-</c> on the base side, unchanged on the head side.</summary>
    internal static void Files(StringBuilder sb, List<ChangedFile> files)
    {
        foreach (var f in files)
        {
            sb.Append($"## `{f.Path}`");
            if (f.Deleted) sb.Append(" (deleted)");
            else if (f.OldPath is { } old) sb.Append($" (renamed from `{old}`: cite its `-` lines as `{old}:N`)");
            sb.Append("\n\n");
            var lines = new StringBuilder();
            foreach (var (kind, line, text) in f.Lines)
                lines.Append(kind).Append(' ').Append(line.ToString(CultureInfo.InvariantCulture).PadLeft(5)).Append("  ").Append(text).Append('\n');
            sb.Append(Untrusted.Block($"the change to {f.Path}", lines.ToString())).Append('\n');
        }
    }

    static JsonObject Part(JsonObject state, int n) => state["parts"]!.AsArray().OfType<JsonObject>().Single(p => (int)p["n"]! == n);
    static void Save(string dir, JsonObject state) => Quotes.WriteAtomic(Path.Combine(dir, StateFile), CanonicalJson.Serialize(state));
    static void SavePart(string pdir, JsonObject ps) => Quotes.WriteAtomic(Path.Combine(pdir, StateFile), CanonicalJson.Serialize(ps));
    static JsonObject? LoadPart(string dir, int n) => PageRun.LoadJson(Path.Combine(PartDir(dir, n), StateFile)) as JsonObject;

    static void MoveStage(Role role, string root, JsonObject ps, string to, string reason) =>
        StateChanges.Apply(root, ps, role.Kind, (string)ps["id"]!, to, StateActor.Code("stangent pr review"), reason);

    // ---- money: one cap for every AI step of the review (D561 (3), D574) ---------------------------------------------------

    static Usage PartUsage(string dir, int n) => LoadPart(dir, n) is { } s ? Usage.FromJson(s["usage"]) : Usage.None;

    /// <summary>What the run has spent: its parts' calls, and what an earlier run for the same change spent before it was
    /// prepared again (<c>carriedUsd</c>).</summary>
    static Usage Spent(string dir, JsonObject state) =>
        state["parts"]!.AsArray().OfType<JsonObject>().Select(p => PartUsage(dir, (int)p["n"]!))
            .Aggregate(Usage.None with { CostUsd = (double?)state["carriedUsd"] ?? 0 }, (a, b) => a.Add(b));

    static double SpentOn(string prDir, Role role, string from, string head)
    {
        var dir = Path.Combine(prDir, role.Name);
        return PageRun.LoadJson(Path.Combine(dir, StateFile)) is JsonObject s && (string?)s["from"] == from && (string?)s["head"] == head
            ? Spent(dir, s).CostUsd : 0;
    }

    /// <summary>What the explanation, the second reading and the check of this change (<paramref name="from"/> to
    /// <paramref name="head"/>) have spent, for the rules check's share of the same cap; nothing for a run in
    /// <paramref name="prDir"/> that is for another change.</summary>
    public static double SpentOn(string prDir, string from, string head) => Roles.Sum(r => SpentOn(prDir, r, from, head));

    /// <summary>What's left of the cap, the other steps' spending on the same change counted; with <c>none</c>, no total.</summary>
    static double LeftUsd(Role role, string dir, JsonObject state)
    {
        if ((double?)state["capUsd"] is not { } cap) return double.MaxValue;
        var prDir = Path.GetDirectoryName(dir)!;
        string from = (string)state["from"]!, head = (string)state["head"]!;
        return cap - Spent(dir, state).CostUsd - Roles.Where(r => r != role).Sum(r => SpentOn(prDir, r, from, head)) - PrStandards.SpentOn(prDir, from, head);
    }

    /// <summary>The step's limits for the current part, as the rules reviewer's (<see cref="PrStandards.Limits"/>).</summary>
    static JsonObject Limits(Role role, StangentRepo repo, string dir, JsonObject state)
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
            ["maxBudgetUsd"] = Usage.Budget(Math.Min(partLeft, LeftUsd(role, dir, state))),
        };
    }

    /// <summary>The driver's next call: the step's agent on the current part, in a worktree of the head; checked by its own
    /// command.</summary>
    static JsonObject Step(Role role, StangentRepo repo, string dir, JsonObject state, string status)
    {
        var n = (int)state["current"]!;
        var pdir = PartDir(dir, n);
        var root = repo.Root;
        var prompt = $"Input: {Rel(root, Path.Combine(pdir, InputFile))}\nWrite your JSON to: {Rel(root, Path.Combine(pdir, OutputFile))}";
        if (status == "retry")
            prompt += $"\nYour previous attempt: {Rel(root, Path.Combine(pdir, "previous-" + OutputFile))}\nWhat to fix: {Rel(root, Path.Combine(pdir, "feedback.md"))}";
        var step = new RunStep(status, "review", role.Agent, prompt, Rel(root, Path.Combine(pdir, OutputFile)), Schema: role.OutputSchema);
        var next = (JsonObject)step.ToJson("pr review")["next"]!.DeepClone();
        next["check"] = role.CheckCommand;
        next["limits"] = Limits(role, repo, dir, state);
        next["commit"] = (string)state["head"]!;
        next["part"] = n;
        return next;
    }

    // ---- pr explain-check, read-check, prove-check ----------------------------------------------------------------------------

    /// <summary>
    /// <c>pr explain-check</c>: the current part's answer checked by code. Every change and risk cites at least one line the
    /// change adds or removes; a cite that isn't one is trimmed; an item left with none is dropped and said. One retry per
    /// part while money is left; then the next part, or the files left are named.
    /// </summary>
    public static JsonObject Check(StangentRepo repo, Usage? usage) => Check(Explainer, repo, usage);

    /// <summary><c>pr read-check</c>, <c>pr prove-check</c>: the same check for the second reader's risks (D574 (1)) and the
    /// checker's verdicts, each quote word for word at its line (D574 (3)).</summary>
    public static JsonObject Check(Role role, StangentRepo repo, Usage? usage)
    {
        var root = repo.Root;
        var dir = RunDir(root, role);
        var state = PageRun.LoadJson(Path.Combine(dir, StateFile)) as JsonObject
            ?? throw new StangentException("not_prepared", $"No {role.Who} run: run `stangent pr review --base <ref> --head <ref> --max-cost <usd>` first.", ExitCodes.Usage);
        if ((bool?)state["done"] == true) return Done(role, dir, state);
        var n = (int)state["current"]!;
        var pdir = PartDir(dir, n);
        var ps = LoadPart(dir, n) ?? throw new StangentException("not_prepared", $"Part {n} of {role.Who}'s run was never prepared: run `stangent pr review` again.", ExitCodes.Usage);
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
                throw new StangentException("no_output", $"The retry has no answer yet ({Rel(root, outPath)}). Run {role.Who} with the retry's prompt, or pass --usage for a call that returned nothing.", ExitCodes.Usage);
            ps["usage"] = Usage.FromJson(ps["usage"]).Add(usage ?? Usage.None).ToJson();
            SavePart(pdir, ps);

            var errors = new List<string>();
            var output = PageChecks.Parse(File.Exists(outPath) ? File.ReadAllText(outPath) : "", errors) as JsonObject;
            if (errors.Count == 0 && output is null) errors.Add("The output isn't a JSON object.");
            if (errors.Count == 0) errors.AddRange(SchemaRegistry.Embedded.ValidateDeep(role.OutputSchema, output!.ToJsonString()).Select(e => $"Schema: {e}"));
            if (output is null && (!File.Exists(outPath) || new FileInfo(outPath).Length == 0))
                errors.Insert(0, "You returned no answer (most likely you ran out of turns or budget). This time, answer sooner.");

            var problems = new List<string>(errors);
            var items = errors.Count > 0 ? new Items(new JsonObject(), [], [], "")
                : role == Prover ? Verdicts(root, (string)state["head"]!, pdir, Part(state, n), output!)
                : Explained(dir, pdir, output!);
            problems.AddRange(items.Problems);

            // A retry only while money is left for it (as the rules check, D557's fresh check).
            if (problems.Count > 0 && (bool?)ps["retryUsed"] != true && LeftUsd(role, dir, state) >= 0.01)
            {
                ps["retryUsed"] = true;
                MoveStage(role, root, ps, "retry", "the code check failed");
                SavePart(pdir, ps);
                var sb = new StringBuilder(role == Prover
                    ? "# The code check failed\n\nWrite the whole answer again, fixing every problem below (verdicts that passed may stay as they were). After one more check, a verdict that still fails is treated as unproven:\n\n"
                    : "# The code check failed\n\nWrite the whole answer again, fixing every problem below (items that passed may stay as they were; drop one you can't tie to a changed line). After one more check, an item that still cites no changed line is dropped:\n\n");
                foreach (var e in problems.Concat(items.Notes).Take(40)) sb.Append($"- {e}\n");
                File.WriteAllText(Path.Combine(pdir, "feedback.md"), sb.ToString());
                var previous = Path.Combine(pdir, "previous-" + OutputFile);
                if (File.Exists(outPath)) File.Move(outPath, previous, overwrite: true); else File.WriteAllText(previous, "(no output)");
                state["step"] = "retry";
                Save(dir, state);
                return new JsonObject
                {
                    ["run"] = "retry", ["part"] = n,
                    ["problems"] = new JsonArray([.. problems.Select(p => (JsonNode)p)]),
                    ["summary"] = $"{problems.Count} problem(s); {role.Who} gets one retry.",
                    ["next"] = Step(role, repo, dir, state, "retry"),
                };
            }

            // An answer that never parsed fails the part; one whose items were all dropped is checked with none kept.
            stage = errors.Count > 0 ? "failed" : "checked";
            var result = items.Result;
            result["run"] = stage;
            result["dropped"] = new JsonArray([.. items.Dropped.Select(d => (JsonNode)d)]);
            Quotes.WriteAtomic(Path.Combine(pdir, ResultFile), CanonicalJson.Serialize(result));
            MoveStage(role, root, ps, stage, stage == "failed" ? "no usable answer" : items.Kept);
            SavePart(pdir, ps);
            summary = stage == "failed" ? $"{Capital(role.Who)} gave no usable answer." : items.Kept + ".";
        }
        Part(state, n)["result"] = stage;
        var parts = state["parts"]!.AsArray().OfType<JsonObject>().ToList();
        var after = parts.FirstOrDefault(p => (int)p["n"]! > n);
        if (after is not null && LeftUsd(role, dir, state) >= 0.01)
        {
            BeginPart(role, root, dir, state, (int)after["n"]!);
            return new JsonObject
            {
                ["run"] = "prepared", ["part"] = n, ["partResult"] = stage,
                ["summary"] = $"Part {n} {stage}: {summary} Next, part {after["n"]} of {parts.Count}.",
                ["next"] = Step(role, repo, dir, state, "prepared"),
            };
        }
        Close(dir, state, n);
        return Done(role, dir, state);
    }

    /// <summary>One part's answer as code kept it: the result's fields, the problems a retry fixes, notes for the retry (a cite
    /// trimmed), what was dropped, and a line saying what was kept.</summary>
    internal sealed record Items(JsonObject Result, List<string> Problems, List<string> Dropped, string Kept, List<string>? NotesOrNull = null)
    {
        public List<string> Notes => NotesOrNull ?? [];
    }

    /// <summary>The explainer's and the second reader's answer: every change, risk and rule cites a changed line; a rule names
    /// one it was given and quotes it word for word.</summary>
    internal static Items Explained(string dir, string pdir, JsonObject output)
    {
        var problems = new List<string>();
        var notes = new List<string>();
        var dropped = new List<string>();
        var changes = new JsonArray();
        var risks = new JsonArray();
        var rules = new JsonArray();
        var changed = Changed(Parse(File.ReadAllText(Path.Combine(pdir, ChangeFile))));
        var i = 0;
        foreach (var c in output["changes"]?.AsArray().OfType<JsonObject>() ?? [])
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
        // D564 (3): a rule it goes against names a rule it was given and quotes it word for word (as D557's rules check), on a
        // changed line.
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
        var kept = output["changes"] is null
            ? $"{risks.Count} risk(s) kept, {dropped.Count} dropped by the code check"
            : $"{changes.Count} change(s), {risks.Count} worth checking, {dropped.Count} dropped by the code check";
        return new Items(new JsonObject { ["changes"] = changes, ["risks"] = risks, ["rules"] = rules }, problems, dropped, kept, notes);
    }

    /// <summary>D574 (3): the checker's verdicts. Each names a risk of its part, once; a confirmed one has its own rating; a
    /// confirmed or wrong one quotes at least one line word for word at its <c>path:line</c>, in the head's file or a line the
    /// change removes (its base-side number). A quote that isn't is trimmed; a verdict left with none is dropped and said, so
    /// its risk stays unproven. Every risk of the part gets a verdict, else a retry.</summary>
    static Items Verdicts(string root, string head, string pdir, JsonObject part, JsonObject output)
    {
        var problems = new List<string>();
        var notes = new List<string>();
        var dropped = new List<string>();
        var kept = new JsonArray();
        var given = (part["risks"] as JsonArray ?? []).Select(x => (string)x!).ToList();
        var removed = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var f in Parse(File.ReadAllText(Path.Combine(pdir, ChangeFile))))
            foreach (var (line, text) in f.Removed) removed.TryAdd($"{f.BasePath}:{line}", text);
        var heads = new Dictionary<string, string[]?>(StringComparer.Ordinal);
        string? HeadLine(string path, int line)
        {
            if (!heads.TryGetValue(path, out var lines))
            {
                var shown = FixGit.Run(root, "show", $"{head}:./{path}");
                heads[path] = lines = shown.Ok ? shown.Out.Replace("\r\n", "\n").Split('\n') : null;
            }
            return lines is not null && line >= 1 && line <= lines.Length ? lines[line - 1] : null;
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var v in output["verdicts"]!.AsArray().OfType<JsonObject>())
        {
            var id = (string)v["risk"]!;
            var verdict = (string)v["verdict"]!;
            var why = Flat((string)v["why"]!);
            if (!given.Contains(id))
            {
                problems.Add($"a verdict names {id}, which isn't one of the risks given ({string.Join(", ", given)})");
                dropped.Add($"{id}: not a risk it was given");
                continue;
            }
            if (!seen.Add(id))
            {
                problems.Add($"{id} has more than one verdict: give one");
                dropped.Add($"{id}: a second verdict");
                continue;
            }
            if (verdict == "confirmed" && v["impact"] is null)
            {
                problems.Add($"{id} is confirmed with no `impact`: rate the harm yourself");
                dropped.Add($"{id} (confirmed): no rating");
                continue;
            }
            var quotes = new JsonArray();
            foreach (var q in v["quotes"]!.AsArray().OfType<JsonObject>())
            {
                var at = ((string)q["at"]!).Replace('\\', '/').TrimStart('/');
                if (at.StartsWith("./", StringComparison.Ordinal)) at = at[2..];
                var text = Words((string)q["text"]!);
                var colon = at.LastIndexOf(':');
                if (colon <= 0 || !int.TryParse(at[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                {
                    notes.Add($"{id}: `{at}` is not path:line");
                    continue;
                }
                var path = at[..colon];
                var where = new[] { HeadLine(path, number), removed.GetValueOrDefault(at) }.OfType<string>().Select(Words).ToList();
                // Word for word in that line, whole words at both ends, and enough of it to mean something: six characters
                // besides spaces (fresh check: a blank quote of a blank line, or "ever" inside "never", passed).
                var bounded = $"{(char.IsLetterOrDigit(text.FirstOrDefault()) || text.FirstOrDefault() == '_' ? @"(?<![\w])" : "")}{Regex.Escape(text)}{(char.IsLetterOrDigit(text.LastOrDefault()) || text.LastOrDefault() == '_' ? @"(?![\w])" : "")}";
                var holds = text.Count(c => !char.IsWhiteSpace(c)) >= 6 && where.Any(l => Regex.IsMatch(l, bounded));
                if (!holds)
                {
                    notes.Add($"{id}: \"{Clip(text)}\" is not word for word at `{at}` (the head's file, or a line the change removes)");
                    continue;
                }
                quotes.Add(new JsonObject { ["at"] = at, ["text"] = text });
            }
            if (verdict != "cant-tell" && quotes.Count == 0)
            {
                problems.Add($"{id} ({verdict}): no quote is word for word at its line; copy the lines that prove it exactly, or answer cant-tell");
                dropped.Add($"{id} ({verdict}): no quote held at its line");
                continue;
            }
            // Kept as `answer`: one call's result, never a state that moves.
            var o = new JsonObject { ["risk"] = id, ["answer"] = verdict, ["why"] = why, ["quotes"] = quotes };
            if (verdict == "confirmed") o["impact"] = (string)v["impact"]!;
            kept.Add(o);
        }
        foreach (var id in given.Where(g => !seen.Contains(g)))
        {
            problems.Add($"{id} has no verdict: answer every risk given");
            dropped.Add($"{id}: no verdict");
        }
        return new Items(new JsonObject { ["verdicts"] = kept }, problems, dropped, $"{kept.Count} verdict(s) kept, {dropped.Count} dropped by the code check", notes);
    }

    /// <summary>The run ends after part <paramref name="n"/>: the parts after it are named as not done, the cap spent.</summary>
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
    public static JsonObject Record(StangentRepo repo, Usage usage) => Record(Explainer, repo, usage);

    public static JsonObject Record(Role role, StangentRepo repo, Usage usage)
    {
        var dir = RunDir(repo.Root, role);
        var state = PageRun.LoadJson(Path.Combine(dir, StateFile)) as JsonObject
            ?? throw new StangentException("not_prepared", $"No {role.Who} run to record a cost against.", ExitCodes.Usage);
        var n = (int)state["current"]!;
        if (LoadPart(dir, n) is { } ps)
        {
            ps["usage"] = Usage.FromJson(ps["usage"]).Add(usage).ToJson();
            SavePart(PartDir(dir, n), ps);
        }
        return new JsonObject { ["run"] = "recorded", ["costUsd"] = usage.CostUsd, ["summary"] = $"${usage.CostUsd.ToString(CultureInfo.InvariantCulture)} recorded against part {n} of {role.Who}'s run, unchecked." };
    }

    static JsonObject Done(Role role, string dir, JsonObject state)
    {
        var results = Results(dir, state);
        // The whole run: checked when any part was, failed when none gave a usable answer.
        var any = state["parts"]!.AsArray().OfType<JsonObject>().Any(p => (string?)p["result"] == "checked");
        var done = new JsonObject
        {
            ["run"] = any ? "checked" : "failed",
            ["summary"] = Words(role, dir, state), ["next"] = new JsonObject { ["action"] = "none" },
        };
        if (role == Prover) done["verdicts"] = results.Sum(r => r["verdicts"]?.AsArray().Count ?? 0);
        else
        {
            if (role == Explainer) done["changes"] = results.Sum(r => r["changes"]?.AsArray().Count ?? 0);
            done["risks"] = results.Sum(r => r["risks"]?.AsArray().Count ?? 0);
        }
        return done;
    }

    // ---- the code check ---------------------------------------------------------------------------------------------------

    /// <summary>Every <c>path:line</c> the change adds (head side) or removes (base side).</summary>
    internal static HashSet<string> Changed(List<ChangedFile> files)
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
    internal static (JsonArray Kept, List<string> Bad) Cites(JsonArray cites, HashSet<string> changed)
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

    internal static string Flat(string text) => Regex.Replace(text.Trim(), @"\s+", " ");

    /// <summary>Text compared word for word: spacing and curly quotes made plain, nothing else (case and words kept).</summary>
    static string Words(string text) => Flat(text.Replace('‘', '\'').Replace('’', '\'').Replace('“', '"').Replace('”', '"'));
    static string Clip(string s) => s.Length > 80 ? s[..80] + "…" : s;
    static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    // ---- folding the run into the review ----------------------------------------------------------------------------------

    static List<JsonObject> Results(string dir, JsonObject state) => [.. state["parts"]!.AsArray().OfType<JsonObject>()
        .Select(p => PageRun.LoadJson(Path.Combine(PartDir(dir, (int)p["n"]!), ResultFile)) as JsonObject).OfType<JsonObject>()];

    static List<JsonObject> All(List<JsonObject> results, string key) => [.. results.SelectMany(r => r[key]?.AsArray().OfType<JsonObject>() ?? [])];

    static List<string> Dropped(List<JsonObject> results) => [.. results.SelectMany(r => r["dropped"]?.AsArray().Select(d => (string)d!) ?? [])];

    static JsonObject Base(Role role, JsonObject state, bool done) => new()
    {
        [role.Flag] = done,
        ["cap"] = (double?)state["capUsd"] is { } c ? c : "none",
    };

    static JsonArray NotDoneFiles(Role role, JsonObject state)
    {
        var list = state["notExplained"]!.DeepClone().AsArray();
        foreach (var p in state["parts"]!.AsArray().OfType<JsonObject>().Where(p => (string?)p["result"] == "failed"))
            foreach (var f in p["files"]!.AsArray())
                list.Add(new JsonObject { ["file"] = (string)f!, ["why"] = $"{role.Who} gave no usable answer for its part" });
        return list;
    }

    static JsonObject Fold(Role role, string dir, JsonObject state)
    {
        var results = Results(dir, state);
        var parts = state["parts"]!.AsArray().OfType<JsonObject>().ToList();
        var section = Base(role, state, parts.Any(p => (string?)p["result"] == "checked"));
        section["by"] = "AI";
        if (role == Prover)
        {
            section["verdicts"] = new JsonArray([.. All(results, "verdicts").Select(v => (JsonNode)v.DeepClone())]);
            // Each risk given whose part never ran, or whose verdict code dropped, has none: it stays unproven.
            section["unanswered"] = new JsonArray([.. parts.SelectMany(p => p["risks"]?.AsArray().Select(r => (string)r!) ?? [])
                .Except(All(results, "verdicts").Select(v => (string)v["risk"]!), StringComparer.Ordinal).Select(r => (JsonNode)r)]);
        }
        else
        {
            if (role == Explainer) section["changes"] = new JsonArray([.. All(results, "changes").Select(c => (JsonNode)c.DeepClone())]);
            section["risks"] = new JsonArray([.. All(results, "risks").Select(r => (JsonNode)r.DeepClone())]);
            if (role == Explainer) section["rules"] = new JsonArray([.. All(results, "rules").Select(r => (JsonNode)r.DeepClone())]);
        }
        section["dropped"] = new JsonArray([.. Dropped(results).Select(d => (JsonNode)d)]);
        section[NotKey(role)] = NotDoneFiles(role, state);
        section["parts"] = parts.Count;
        section["costUsd"] = Math.Round(Spent(dir, state).CostUsd, 4);
        section["why"] = Words(role, dir, state);
        return section;
    }

    static string Words(Role role, string dir, JsonObject state)
    {
        var parts = state["parts"]!.AsArray().OfType<JsonObject>().ToList();
        var results = Results(dir, state);
        var dropped = Dropped(results);
        var left = NotDoneFiles(role, state).OfType<JsonObject>().ToList();
        if (!parts.Any(p => (string?)p["result"] == "checked"))
        {
            if (parts.Count == 0) return $"{role.Not}: nothing to check";
            var noun = role == Prover ? "risk(s) not checked" : role == Reader ? "file(s) not read" : "file(s) not explained";
            var count = role == Prover ? parts.Sum(p => p["risks"]?.AsArray().Count ?? 0) : left.Count;
            return parts.Any(p => (string?)p["result"] == "failed")
                ? $"{role.Not}: {role.Who} gave no usable answer ({count} {noun})"
                : $"{role.Not}: the cap (${state["capUsd"]}) ran out before any part was {(role == Explainer ? "explained" : role == Reader ? "read" : "checked")} ({count} {noun})";
        }
        StringBuilder sb;
        if (role == Explainer)
        {
            var against = All(results, "rules").Count;
            sb = new StringBuilder($"Explained by AI: {All(results, "changes").Count} change(s) and {All(results, "risks").Count} thing(s) worth checking{(against > 0 ? $", {against} PM rule(s) it seems to go against" : "")}, every sentence tied to a changed line");
        }
        else if (role == Reader) sb = new StringBuilder($"Read again by a second AI that never saw the first answer: {All(results, "risks").Count} risk(s), each tied to a changed line");
        else
        {
            var verdicts = All(results, "verdicts");
            sb = new StringBuilder($"Checked by AI: {verdicts.Count(v => (string?)v["answer"] == "confirmed")} confirmed, {verdicts.Count(v => (string?)v["answer"] == "wrong")} wrong, {verdicts.Count(v => (string?)v["answer"] == "cant-tell")} can't tell, every verdict but can't tell resting on lines quoted word for word");
        }
        // Fresh check: a rule is also dropped for its quote, so the reason isn't always a missing changed line.
        if (dropped.Count > 0) sb.Append($"; {dropped.Count} dropped by the code check");
        if (left.Count > 0) sb.Append($"; {left.Count} file(s) not {(role == Explainer ? "explained" : role == Reader ? "read" : "checked")}: {string.Join(", ", left.Select(n => $"`{n["file"]}` ({n["why"]})"))}");
        // D564 (1): no cost in the review's words; it stays in the JSON (`costUsd`).
        if (parts.Count > 1) sb.Append($" ({parts.Count} parts by folder)");
        return sb.ToString();
    }
}
