using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Spec.Pages;
using Stangent.Tickets.Skills;
using FixGit = Stangent.Tickets.Fix.Git;

namespace Stangent.Tickets.Review;

/// <summary>
/// Phase 6 layer 3 (D542 (2), D557): the PR review's AI standards check, D443's <c>skills review</c> run over the PR's change.
/// <b>Code prepares</b> (<c>pr review --max-cost</c>, or <c>review.maxCost</c>): the rule files committed at the base (standing
/// files, every skill's <c>SKILL.md</c>, pinned packs included (D438), <c>DESIGN.md</c>), read from git, and the change from the
/// merge base to the head, split by folder into parts of at most <see cref="SkillReview.MaxDiffChars"/> characters (D542 (4)).
/// <b>An agent answers</b> each part (<c>stangent-skill-reviewer</c>, read-only in a throwaway worktree of the head, run by
/// <c>plugin/scripts/pr-review-run.sh</c>). <b>Code checks</b> (<c>pr review-check</c>, <see cref="SkillReview.CheckWith"/>): a
/// finding is kept only if its rule is quoted word for word from one of those rule files and its line is one the change adds,
/// holding the quoted code; one retry per part. A later <c>pr review</c> of the same change folds the kept findings in as line
/// comments with keys, so posting (<see cref="PrPost"/>) carries them unchanged. Without a cap the rules aren't checked by AI
/// (D126); files left when the cap runs out are named. Never a block.
/// </summary>
public static class PrStandards
{
    public const string Kind = "standards";
    /// <summary>Each part's reviewer call: at most this, never more than what's left of the cap. A part can be a full
    /// 60,000-character diff with a pack's rules beside it, more than the fix loop's small changes (D443's $0.30).</summary>
    public const double PartUsd = 0.5;
    const string StateFile = "state.json";
    const string RulesFile = "rules.json";
    const string ChangeFile = "change.diff";

    public static string RunDir(string root) => Path.Combine(root, ".stangent", "pr", "standards");
    static string PartDir(string dir, int n) => Path.Combine(dir, $"part-{n}");
    static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    /// <summary>The cap chosen: dollars, or <c>none</c> (each call's own cap, no total). Null when neither <c>--max-cost</c> nor
    /// <c>review.maxCost</c> says (D126: no paid step without a choice).</summary>
    public sealed record Budget(double? TotalUsd, string Chosen)
    {
        public string Text => TotalUsd is { } t ? t.ToString(CultureInfo.InvariantCulture) : "none";
    }

    /// <summary>D606: the cap a free review passes on purpose (no Claude login in CI, `--free`, a re-review after a merge), so
    /// a section says why no AI ran instead of "no cost limit set".</summary>
    public const string Free = "free";
    public const string FreeWhy = "the free review: no AI step (CI with no Claude login, `--free`, or a re-review after a merge)";

    /// <summary>Why no AI ran for this cap: on purpose, or no cap was set.</summary>
    public static string NoCapWhy(string? maxCost) => maxCost == Free ? FreeWhy : "no cost limit set (--max-cost, or review.maxCost in stangent.yaml)";

    public static Budget? Choose(StangentConfig config, string? maxCost)
    {
        if (maxCost == Free) return null;
        var (value, from) = maxCost is not null ? (maxCost, "--max-cost") : (config.Review.MaxCost, "review.maxCost");
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();
        if (value == "none") return new Budget(null, "none");
        // A call's own budget can't go below a cent, so a smaller cap couldn't be kept (fresh check, D557).
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d >= 0.01) return new Budget(d, "usd");
        throw new StangentException(from == "--max-cost" ? "usage" : "invalid_config", $"{from} takes a dollar figure of at least 0.01 (0.5) or `none`, not '{value}'.", ExitCodes.Usage);
    }

    // ---- the rules at the base ------------------------------------------------------------------------------------------------

    /// <summary>
    /// The rule files committed at <paramref name="sha"/>, as <see cref="SkillReview.Rules"/> reads them from disk: the standing
    /// files, each skill's <c>SKILL.md</c> one folder deep (pinned or not), <c>DESIGN.md</c> last. A PR is checked against the
    /// rules the team had when it started, never against rules the PR itself writes (D557 (2)).
    /// </summary>
    public static List<SkillReview.RuleFile> RulesAt(string root, string sha)
    {
        var r = FixGit.Run(root, ["ls-tree", "-r", "--name-only", sha, "--", .. ProjectInstructions.StandingFiles, ProjectInstructions.DesignFile, ProjectInstructions.SkillsDir]);
        if (!r.Ok) return [];
        var prefix = FixGit.Run(root, "rev-parse", "--show-prefix").Out.Trim();
        var paths = r.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.StartsWith(prefix, StringComparison.Ordinal) ? p[prefix.Length..] : p).ToHashSet(StringComparer.Ordinal);
        var ordered = ProjectInstructions.StandingFiles.Where(paths.Contains)
            .Concat(paths.Where(IsSkill).Order(StringComparer.Ordinal))
            .Concat(paths.Contains(ProjectInstructions.DesignFile) ? [ProjectInstructions.DesignFile] : []);
        var rules = new List<SkillReview.RuleFile>();
        foreach (var p in ordered)
        {
            var text = FixGit.Run(root, "show", $"{sha}:./{p}");
            if (text.Ok) rules.Add(new(p, text.Out));
        }
        return rules;
    }

    static bool IsSkill(string p) =>
        p.StartsWith(ProjectInstructions.SkillsDir + "/", StringComparison.Ordinal) && p.EndsWith("/SKILL.md", StringComparison.Ordinal) && p.Count(c => c == '/') == 3;

    static bool IsRuleFile(string p) =>
        ProjectInstructions.StandingFiles.Contains(p) || p == ProjectInstructions.DesignFile || p.StartsWith(ProjectInstructions.SkillsDir + "/", StringComparison.Ordinal);

    // ---- the change, split by folder ------------------------------------------------------------------------------------------

    /// <summary>One file's part of a unified diff: its new path, its text, whether it adds a line.</summary>
    public sealed record FileDiff(string Path, string Text, bool Adds);

    public static List<FileDiff> Files(string diff)
    {
        var blocks = new List<StringBuilder>();
        foreach (var line in diff.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.StartsWith("diff --git ", StringComparison.Ordinal) || blocks.Count == 0) blocks.Add(new StringBuilder());
            blocks[^1].Append(line).Append('\n');
        }
        var files = new List<FileDiff>();
        foreach (var b in blocks)
        {
            var text = b.ToString();
            var parsed = SkillReview.ParseDiff(text);
            if (parsed.Count == 0) continue;   // a deleted file, or no file at all: nothing on the new side
            files.Add(new(parsed[0].Path, text, parsed[0].Added.Count > 0));
        }
        return files;
    }

    /// <summary>
    /// D542 (4): the files that add lines, in path order, grouped by folder into parts of at most <paramref name="max"/>
    /// characters. Neighbouring folders share a part while they fit; a folder too big for one is split between its files; a
    /// single file bigger than a part can't be read by one review and is left out, named with why.
    /// </summary>
    public static (List<List<FileDiff>> Parts, List<(string File, string Why)> Left) Split(List<FileDiff> files, int max)
    {
        var parts = new List<List<FileDiff>>();
        var left = new List<(string, string)>();
        var current = new List<FileDiff>();
        var size = 0;
        void Close() { if (current.Count > 0) parts.Add(current); current = []; size = 0; }
        foreach (var folder in files.Where(f => f.Adds).OrderBy(f => f.Path, StringComparer.Ordinal).GroupBy(f => Folder(f.Path)))
        {
            var group = folder.ToList();
            var whole = group.Sum(f => f.Text.Length);
            if (whole <= max)
            {
                if (size + whole > max) Close();
                current.AddRange(group);
                size += whole;
                continue;
            }
            Close();
            foreach (var f in group)
            {
                if (f.Text.Length > max) { left.Add((f.Path, $"its change is {f.Text.Length} characters; one review reads at most {max}")); continue; }
                if (size + f.Text.Length > max) Close();
                current.Add(f);
                size += f.Text.Length;
            }
            Close();
        }
        Close();
        return (parts, left);
    }

    static string Folder(string path) => path.Contains('/') ? path[..path.LastIndexOf('/')] : "";

    // ---- pr review: the section, and preparing a run --------------------------------------------------------------------------

    /// <summary>
    /// The review's <c>standards</c> section. When a run for this exact change (base, head, diff and rules) is done, its kept
    /// findings become line comments in <paramref name="lineComments"/>; when one is under way, or this call prepares it,
    /// <paramref name="next"/> is the reviewer's step for the driver. <paramref name="from"/> is the commit the change is read
    /// from (the merge base).
    /// </summary>
    public static JsonObject Section(StangentRepo repo, string from, string? head, string? maxCost, JsonArray lineComments, out JsonObject? next)
    {
        next = null;
        var root = repo.Root;
        var rules = RulesAt(root, from);
        if (rules.Count == 0)
            return NotChecked("rules not checked by AI: no committed rule files at the base (CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md)");
        var ruleFiles = new JsonArray([.. rules.Select(r => (JsonNode)r.Path)]);
        var budget = Choose(repo.Config, maxCost);
        if (budget is null)
            return NotChecked($"rules not checked by AI: {NoCapWhy(maxCost)}", ruleFiles);
        if (head is null)
            return NotChecked("rules not checked by AI: the reviewer reads a commit, so pass --head (the working tree isn't one)", ruleFiles);
        AiPolicy.EnsureAllowed(repo.Config, "pr review --max-cost");
        var diff = FixGit.Must(root, "diff", "--relative", "--no-color", "--no-ext-diff", from, head);
        var key = CanonicalJson.Hash(string.Join('\0', [from, head, diff, .. rules.Select(r => r.Path + "\0" + r.Text)]));
        var dir = RunDir(root);
        var state = PageRun.LoadJson(Path.Combine(dir, StateFile)) as JsonObject;
        if ((string?)state?["key"] != key)
        {
            var files = Files(diff);
            var (parts, left) = Split(files, SkillReview.MaxDiffChars);
            if (parts.Count == 0)
                return NotChecked(left.Count > 0 ? "rules not checked by AI: every changed file is too big for one review" : "rules not checked by AI: the change adds no line", ruleFiles, left);
            state = Prepare(root, dir, key, diff, from, head, budget, rules, parts, left, files.Where(f => IsRuleFile(f.Path)).Select(f => f.Path).ToList());
        }
        else Recap(root, dir, state!, budget);
        // Less than a cent left (the explanation counted): no step, since a call's budget floors at a cent (fresh check, D561).
        if ((bool?)state!["done"] != true && Left(dir, state) < 0.01) Close(dir, state, (int)state["current"]! - 1);
        if ((bool?)state["done"] == true) return Fold(dir, state, lineComments);
        next = Step(repo, dir, state, (string?)state["step"] ?? "prepared");
        var section = Base(state, false);
        section["parts"] = state["parts"]!.AsArray().Count;
        section["why"] = $"rules being checked by AI (part {state["current"]} of {state["parts"]!.AsArray().Count}): plugin/scripts/pr-review-run.sh runs the reviewer, then `stangent pr review` again shows its findings";
        return section;
    }

    /// <summary>
    /// The same change with a cap chosen again: the run takes the new cap; parts the old cap left unchecked are taken up again
    /// when the new one leaves money for them (fresh check, D557: a raised cap was ignored).
    /// </summary>
    static void Recap(string root, string dir, JsonObject state, Budget budget)
    {
        if ((double?)state["capUsd"] == budget.TotalUsd && (string?)state["capChosen"] == budget.Chosen) return;
        state["capUsd"] = budget.TotalUsd;
        state["capChosen"] = budget.Chosen;
        var waiting = state["parts"]!.AsArray().OfType<JsonObject>().Where(p => (string?)p["result"] == "not-checked").ToList();
        if ((bool?)state["done"] == true && waiting.Count > 0 && Left(dir, state) >= 0.01)
        {
            var files = waiting.SelectMany(p => p["files"]!.AsArray().Select(f => (string)f!)).ToHashSet(StringComparer.Ordinal);
            var kept = state["notChecked"]!.AsArray().OfType<JsonObject>().Where(n => !files.Contains((string)n["file"]!)).Select(n => (JsonNode)n.DeepClone()).ToList();
            state["notChecked"] = new JsonArray([.. kept]);
            foreach (var p in waiting) p["result"] = "waiting";
            state["done"] = false;
            BeginPart(root, dir, state, (int)waiting[0]["n"]!);
            return;
        }
        Save(dir, state);
    }

    static JsonObject NotChecked(string why, JsonArray? ruleFiles = null, List<(string File, string Why)>? left = null)
    {
        var o = new JsonObject { ["checked"] = false, ["why"] = why };
        if (ruleFiles is not null) o["ruleFiles"] = ruleFiles;
        if (left is { Count: > 0 }) o["notChecked"] = Left(left);
        return o;
    }

    static JsonArray Left(IEnumerable<(string File, string Why)> left) =>
        new([.. left.Select(l => (JsonNode)new JsonObject { ["file"] = l.File, ["why"] = l.Why })]);

    static JsonObject Prepare(string root, string dir, string key, string diff, string from, string head, Budget budget, List<SkillReview.RuleFile> rules,
        List<List<FileDiff>> parts, List<(string File, string Why)> left, List<string> rulesChanged)
    {
        Stangent.Core.RunShelf.Clear(dir);   // AU.2: an earlier run is kept under .stangent/runs/
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, ChangeFile), diff);
        Quotes.WriteAtomic(Path.Combine(dir, RulesFile), CanonicalJson.Serialize(new JsonArray([.. rules.Select(r => (JsonNode)new JsonObject { ["path"] = r.Path, ["text"] = r.Text })])));
        var state = new JsonObject
        {
            ["key"] = key, ["from"] = from, ["head"] = head,
            ["capUsd"] = budget.TotalUsd, ["capChosen"] = budget.Chosen,
            ["ruleFiles"] = new JsonArray([.. rules.Select(r => (JsonNode)r.Path)]),
            ["rulesChanged"] = new JsonArray([.. rulesChanged.Select(r => (JsonNode)r)]),
            ["parts"] = new JsonArray([.. parts.Select((p, i) => (JsonNode)new JsonObject
            {
                ["n"] = i + 1, ["files"] = new JsonArray([.. p.Select(f => (JsonNode)f.Path)]), ["chars"] = p.Sum(f => f.Text.Length), ["result"] = "waiting",
            })]),
            ["notChecked"] = Left(left),
            ["current"] = 1, ["done"] = false,
        };
        BeginPart(root, dir, state, 1);
        return state;
    }

    static void BeginPart(string root, string dir, JsonObject state, int n)
    {
        var part = Part(state, n);
        var text = string.Concat(part["files"]!.AsArray().Select(f => FileText(dir, (string)f!)));
        var files = SkillReview.ParseDiff(text);
        SkillReview.Begin(root, $"pr/{n}", PartDir(dir, n), text, LoadRules(dir), files, PartCap(dir, state), (string)state["capChosen"]!);
        part["result"] = "prepared";
        state["current"] = n;
        state["step"] = "prepared";
        Save(dir, state);
    }

    /// <summary>One file's diff for a part, cut from the whole change saved at prepare.</summary>
    static string FileText(string dir, string path) =>
        Files(File.ReadAllText(Path.Combine(dir, ChangeFile))).FirstOrDefault(f => f.Path == path)?.Text ?? "";

    static JsonObject Part(JsonObject state, int n) => state["parts"]!.AsArray().OfType<JsonObject>().Single(p => (int)p["n"]! == n);

    static List<SkillReview.RuleFile> LoadRules(string dir) =>
        PageRun.LoadJson(Path.Combine(dir, RulesFile))!.AsArray().OfType<JsonObject>().Select(r => new SkillReview.RuleFile((string)r["path"]!, (string)r["text"]!)).ToList();

    static void Save(string dir, JsonObject state) => Quotes.WriteAtomic(Path.Combine(dir, StateFile), CanonicalJson.Serialize(state));

    // ---- money ----------------------------------------------------------------------------------------------------------------

    static Usage PartUsage(string dir, int n) =>
        PageRun.LoadJson(Path.Combine(PartDir(dir, n), "state.json")) is JsonObject s ? Usage.FromJson(s["usage"]) : Usage.None;

    static Usage Spent(string dir, JsonObject state) =>
        state["parts"]!.AsArray().OfType<JsonObject>().Select(p => PartUsage(dir, (int)p["n"]!)).Aggregate(Usage.None, (a, b) => a.Add(b));

    /// <summary>What's left of the cap, the change's explanation counted (one cap for both, D561 (3)); with <c>none</c>, no
    /// total.</summary>
    static double Left(string dir, JsonObject state) =>
        (double?)state["capUsd"] is { } cap
            ? cap - Spent(dir, state).CostUsd - PrExplain.SpentOn(Path.GetDirectoryName(dir)!, (string)state["from"]!, (string)state["head"]!)
            : double.MaxValue;

    /// <summary>What the rules check of this change (<paramref name="from"/> to <paramref name="head"/>) has spent, for the
    /// explanation's share of the same cap; nothing when the run in <paramref name="prDir"/> is for another change.</summary>
    public static double SpentOn(string prDir, string from, string head)
    {
        var dir = Path.Combine(prDir, "standards");
        return PageRun.LoadJson(Path.Combine(dir, StateFile)) is JsonObject s && (string?)s["from"] == from && (string?)s["head"] == head
            ? Spent(dir, s).CostUsd : 0;
    }

    static double PartCap(string dir, JsonObject state) => Usage.Budget(Math.Min(PartUsd, Left(dir, state)));

    /// <summary>The reviewer's limits for the current part, as <see cref="SkillReview.DriverLimits"/>: Read, Grep and Glob in
    /// the repo (the driver moves them to its worktree of the head), 20 turns, the part's cap less what it spent, never more than
    /// what's left of the whole cap.</summary>
    public static JsonObject Limits(StangentRepo repo, string dir, JsonObject state)
    {
        var root = Proof.ClaudeRules.Absolute(repo.Root);
        var n = (int)state["current"]!;
        var part = PageRun.LoadJson(Path.Combine(PartDir(dir, n), "state.json")) as JsonObject;
        var partLeft = ((double?)part?["capUsd"] ?? PartUsd) - PartUsage(dir, n).CostUsd;
        return new JsonObject
        {
            ["root"] = root,
            ["tools"] = "Read,Grep,Glob",
            ["allowedTools"] = new JsonArray($"Read({root}/**)"),
            ["disallowedTools"] = new JsonArray($"Read({root}/.stangent/**)", $"Read({root}/.git/**)"),
            ["permissionMode"] = "dontAsk",
            ["maxTurns"] = SkillReview.MaxTurns,
            ["maxBudgetUsd"] = Usage.Budget(Math.Min(partLeft, Left(dir, state))),
        };
    }

    /// <summary>The driver's next call: the reviewer on the current part, in a worktree of <c>commit</c>.</summary>
    static JsonObject Step(StangentRepo repo, string dir, JsonObject state, string status)
    {
        var n = (int)state["current"]!;
        var step = SkillReview.Next(repo.Root, PartDir(dir, n), status);
        if (status == "retry")
            step = step with { Prompt = step.Prompt + $"\nYour previous attempt: {Rel(repo.Root, SkillReview.PreviousPath(PartDir(dir, n)))}\nWhat to fix: {Rel(repo.Root, SkillReview.FeedbackPath(PartDir(dir, n)))}" };
        var next = (JsonObject)step.ToJson("pr review")["next"]!.DeepClone();
        next["limits"] = Limits(repo, dir, state);
        next["commit"] = (string)state["head"]!;
        next["part"] = n;
        return next;
    }

    // ---- pr review-check ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// <c>pr review-check</c>: the current part's answer checked by code (<see cref="SkillReview.CheckWith"/>, against the base's
    /// rules saved at prepare). A retry is the reviewer's again; a checked or failed part moves on to the next while money is
    /// left, else the rest of the parts are named as not checked. The result's <c>next</c> is the reviewer's step, or none
    /// when the run is done.
    /// </summary>
    public static JsonObject Check(StangentRepo repo, Usage? usage)
    {
        var root = repo.Root;
        var dir = RunDir(root);
        var state = PageRun.LoadJson(Path.Combine(dir, StateFile)) as JsonObject
            ?? throw new StangentException("not_prepared", "No PR standards run: run `stangent pr review --base <ref> --head <ref> --max-cost <usd>` first.", ExitCodes.Usage);
        if ((bool?)state["done"] == true) return Done(dir, state);
        var n = (int)state["current"]!;
        // A retry only while money is left for it, this call's cost counted (fresh check, D557).
        var allowRetry = Left(dir, state) - (usage?.CostUsd ?? 0) >= 0.01;
        var (result, step) = SkillReview.CheckWith(root, () => LoadRules(dir), PartDir(dir, n), usage, allowRetry);
        if (step.Status == "retry")
        {
            state["step"] = "retry";
            Save(dir, state);
            var retry = result.DeepClone().AsObject();
            retry["next"] = Step(repo, dir, state, "retry");
            retry["run"] = "retry";
            return retry;
        }
        // A part checked already (a second review-check after a crash) keeps its own stage, never "current".
        var stage = step.Status is "checked" or "failed" ? step.Status : SkillReview.Stage(PartDir(dir, n)) ?? "failed";
        Part(state, n)["result"] = stage;
        var parts = state["parts"]!.AsArray().OfType<JsonObject>().ToList();
        var after = parts.FirstOrDefault(p => (int)p["n"]! > n);
        if (after is not null && Left(dir, state) >= 0.01)
        {
            BeginPart(root, dir, state, (int)after["n"]!);
            var o = new JsonObject
            {
                ["run"] = "prepared", ["part"] = n, ["partResult"] = stage,
                ["summary"] = $"Part {n} {stage}: {result["summary"]} Next, part {after["n"]} of {parts.Count}.",
            };
            o["next"] = Step(repo, dir, state, "prepared");
            return o;
        }
        Close(dir, state, n);
        return Done(dir, state);
    }

    /// <summary>The run ends after part <paramref name="n"/>: the parts after it not yet checked are named, the cap spent.</summary>
    static void Close(string dir, JsonObject state, int n)
    {
        foreach (var p in state["parts"]!.AsArray().OfType<JsonObject>().Where(p => (int)p["n"]! > n && (string?)p["result"] is not ("checked" or "failed")))
        {
            p["result"] = "not-checked";
            foreach (var f in p["files"]!.AsArray())
                state["notChecked"]!.AsArray().Add(new JsonObject { ["file"] = (string)f!, ["why"] = $"the cap (${state["capUsd"]}) ran out before its part" });
        }
        state["done"] = true;
        state["step"] = "done";
        Save(dir, state);
    }

    /// <summary><c>pr review-check --usage F --record-only</c>: the cost of a call the driver stopped after, added to the current
    /// part with no check, so a later run knows what was spent (fresh check, D557).</summary>
    public static JsonObject Record(StangentRepo repo, Usage usage)
    {
        var dir = RunDir(repo.Root);
        var state = PageRun.LoadJson(Path.Combine(dir, StateFile)) as JsonObject
            ?? throw new StangentException("not_prepared", "No PR standards run to record a cost against.", ExitCodes.Usage);
        SkillReview.Record(PartDir(dir, (int)state["current"]!), usage);
        return new JsonObject { ["run"] = "recorded", ["costUsd"] = usage.CostUsd, ["summary"] = $"${usage.CostUsd.ToString(CultureInfo.InvariantCulture)} recorded against part {state["current"]}, unchecked." };
    }

    static JsonObject Done(string dir, JsonObject state)
    {
        var findings = Findings(dir, state);
        var o = new JsonObject
        {
            ["run"] = "checked", ["findings"] = findings.Count,
            ["summary"] = Words(dir, state, findings.Count),
        };
        o["next"] = new JsonObject { ["action"] = "none" };
        return o;
    }

    // ---- folding the run into the review --------------------------------------------------------------------------------------

    static List<JsonObject> Findings(string dir, JsonObject state) =>
        [.. state["parts"]!.AsArray().OfType<JsonObject>()
            .Select(p => PageRun.LoadJson(Path.Combine(PartDir(dir, (int)p["n"]!), "findings.json")) as JsonObject)
            .Where(f => f is not null)
            .SelectMany(f => f!["findings"]!.AsArray().OfType<JsonObject>())];

    static List<string> Dropped(string dir, JsonObject state) =>
        [.. state["parts"]!.AsArray().OfType<JsonObject>()
            .Select(p => PageRun.LoadJson(Path.Combine(PartDir(dir, (int)p["n"]!), "findings.json")) as JsonObject)
            .Where(f => f is not null)
            .SelectMany(f => f!["dropped"]!.AsArray().Select(d => (string)d!))];

    static JsonObject Base(JsonObject state, bool done) => new()
    {
        ["checked"] = done,
        ["ruleFiles"] = state["ruleFiles"]!.DeepClone(),
        ["rulesFrom"] = (string)state["from"]!,
        ["rulesChanged"] = state["rulesChanged"]!.DeepClone(),
        ["cap"] = (double?)state["capUsd"] is { } c ? c : "none",
    };

    static JsonObject Fold(string dir, JsonObject state, JsonArray lineComments)
    {
        var findings = Findings(dir, state);
        foreach (var f in findings)
            lineComments.Add(PrReview.Comment(Kind, (string)f["at"]!,
                $"Rule (`{f["ruleFile"]}`): \"{f["rule"]}\". {f["why"]} (The AI's reading of a committed rule; code checked the quote and the line. A senior decides.)",
                $"{f["ruleFile"]} {f["rule"]} {f["code"]}"));
        var parts = state["parts"]!.AsArray().OfType<JsonObject>().ToList();
        var anyChecked = parts.Any(p => (string?)p["result"] == "checked");
        var section = Base(state, anyChecked);
        section["findings"] = findings.Count;
        section["dropped"] = new JsonArray([.. Dropped(dir, state).Select(d => (JsonNode)d)]);
        section["notChecked"] = state["notChecked"]!.DeepClone();
        foreach (var p in parts.Where(p => (string?)p["result"] == "failed"))
            foreach (var f in p["files"]!.AsArray())
                section["notChecked"]!.AsArray().Add(new JsonObject { ["file"] = (string)f!, ["why"] = "the reviewer gave no usable answer for its part" });
        section["parts"] = parts.Count;
        var spent = Spent(dir, state);
        section["costUsd"] = Math.Round(spent.CostUsd, 4);
        section["why"] = Words(dir, state, findings.Count);
        return section;
    }

    static string Words(string dir, JsonObject state, int found)
    {
        var parts = state["parts"]!.AsArray().OfType<JsonObject>().ToList();
        var rules = state["ruleFiles"]!.AsArray().Select(r => $"`{r}`");
        var notChecked = state["notChecked"]!.AsArray().Count + parts.Where(p => (string?)p["result"] == "failed").Sum(p => p["files"]!.AsArray().Count);
        var dropped = Dropped(dir, state).Count;
        if (!parts.Any(p => (string?)p["result"] == "checked"))
            return parts.Any(p => (string?)p["result"] == "failed")
                ? $"rules not checked by AI: the reviewer gave no usable answer ({notChecked} file(s) not checked)"
                : $"rules not checked by AI: the cap (${state["capUsd"]}) ran out before any part was checked ({notChecked} file(s) not checked)";
        var sb = new StringBuilder($"Rules checked by AI against the base's {state["ruleFiles"]!.AsArray().Count} rule file(s) ({string.Join(", ", rules)})");
        sb.Append(found == 0 ? ": no added line breaks one" : $": {found} finding(s), each on its line");
        if (dropped > 0) sb.Append($"; {dropped} dropped by the code check (rule not quoted word for word, or not an added line)");
        if (notChecked > 0) sb.Append($"; {notChecked} file(s) not checked: {string.Join(", ", state["notChecked"]!.AsArray().Select(n => $"`{n!["file"]}` ({n["why"]})"))}");
        if (state["rulesChanged"]!.AsArray().Count > 0) sb.Append($"; this change edits rule file(s) {string.Join(", ", state["rulesChanged"]!.AsArray().Select(r => $"`{r}`"))}, checked against the base's words");
        sb.Append($" (${Math.Round(Spent(dir, state).CostUsd, 2).ToString(CultureInfo.InvariantCulture)}");
        if (parts.Count > 1) sb.Append($", {parts.Count} parts by folder");
        sb.Append(')');
        return sb.ToString();
    }
}
