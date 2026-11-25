using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Spec.Pages;
using Stangent.Tickets.Proof;
using Stangent.Tickets.Skills;

namespace Stangent.Tickets.Fix;

/// <summary>
/// D442 (1), D446: the <c>standards</c> check, after every code check passed. The fix's own change (its edited files since
/// the proof's test, or since the last slice) is checked against the repo's committed rule files by D443's check: the
/// reviewer agent (<c>stangent-skill-reviewer</c>, read-only in the fixer's worktree) judges whether an added line breaks a
/// rule, and code keeps a finding only when its rule is quoted word for word from one rule file and its line is one the
/// change adds (<see cref="SkillReview.CheckIn"/>, with its one retry). A kept finding fails the check, which goes back to
/// the fixer like any other check's failure. No committed rule files, or a change that adds no line, skips it (D111); a
/// change too big for one review, a reviewer with no usable answer, or no money left for the call is "not checked", never
/// passed. The reviewer's calls count against the ticket's (or slice's) cap.
/// </summary>
public static partial class FixLoop
{
    public const string Reviewer = SkillReview.Reviewer;

    static string StandardsDir(FixPaths paths) => Path.Combine(paths.Dir, "standards");

    static double ReviewsUsd(JsonObject state) => (state["reviews"] as JsonArray ?? []).Sum(c => (double)c!["costUsd"]!);

    /// <summary>Every AI call of the run after the proof: the fixer's and the reviewer's.</summary>
    static double CallsUsd(JsonObject state) => state["calls"]!.AsArray().Sum(c => (double)c!["costUsd"]!) + ReviewsUsd(state) + LooksUsd(state);

    /// <summary>The reviewer's cap: its own $0.30 (D443), never more than what's left of the ticket's or slice's cap.</summary>
    static double ReviewBudget(JsonObject state) => Math.Round(Math.Max(0.01, Math.Min(SkillReview.DefaultUsd, Left(state))), 4);

    static CheckResult NotChecked(string why, string output = "") => new("standards", "not-checked", why, output);

    /// <summary>
    /// Every code check passed: the review is prepared and null returned (the reviewer runs next), or the check's result
    /// when no review is needed or possible.
    /// </summary>
    static CheckResult? BeginStandards(StangentRepo repo, FixPaths paths, JsonObject state, int round, int index)
    {
        var wtRoot = WorktreeRoot(paths, state);
        // The rules are the developers' (D430): a fix that edits one would be checked against its own words, so it fails
        // here, by code, whatever the fixer's limits let through.
        var touched = (state["edited"] as JsonArray ?? []).Select(e => (string)e!).Where(IsRuleFile).ToList();
        if (touched.Count > 0)
            return new("standards", "failed", $"the fix edited the repo's rule file(s) {string.Join(", ", touched.Select(t => $"`{t}`"))}: they're the developers', so put them back as they were", string.Join('\n', touched));
        var rules = SkillReview.Rules(wtRoot);
        if (rules.Count == 0)
            return new("standards", "skipped", "no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against", "");
        var diff = FixDiff(paths, state);
        var files = SkillReview.ParseDiff(diff);
        var added = files.Sum(f => f.Added.Count);
        if (added == 0) return new("standards", "skipped", "the change adds no line, so no line can break a rule", diff);
        if (diff.Length > SkillReview.MaxDiffChars)
            return NotChecked($"the change is {diff.Length} characters; one review reads at most {SkillReview.MaxDiffChars}");
        if (Left(state) < 0.01)
            return NotChecked($"nothing is left of the {(IsFeature(state) ? "slice's" : "ticket's")} cap for the reviewer");
        var dir = StandardsDir(paths);
        SkillReview.Begin(repo.Root, $"fix/{paths.Key}", dir, diff, rules, files, ReviewBudget(state), "usd");
        state["standards"] = new JsonObject
        {
            ["round"] = round, ["index"] = index, ["input"] = paths.Relative(SkillReview.InputPath(dir)),
            ["ruleFiles"] = new JsonArray([.. rules.Select(r => (JsonNode)r.Path)]), ["addedLines"] = added, ["files"] = files.Count,
        };
        return null;
    }

    /// <summary>A path <see cref="SkillReview.Rules"/> could read rules from: a standing file, a skill's folder, <c>DESIGN.md</c>.</summary>
    static bool IsRuleFile(string path) =>
        path is "CLAUDE.md" or ".claude/CLAUDE.md" or "AGENTS.md" or "DESIGN.md" || path.StartsWith(".claude/skills/", StringComparison.Ordinal);

    /// <summary>
    /// The fix's change as a git diff, paths relative to the stangent root: each edited file (the frozen tests, stangent's
    /// folder and the copied files already left out of <c>edited</c>) against the commit the round started from, a new
    /// file against nothing. The worktree as the fixer left it, nothing staged or committed.
    /// </summary>
    static string FixDiff(FixPaths paths, JsonObject state)
    {
        var wtRoot = WorktreeRoot(paths, state);
        var prefix = (string?)state["prefix"] ?? "";
        var from = (string)state["testCommit"]!;
        var sb = new StringBuilder();
        foreach (var file in (state["edited"] as JsonArray ?? []).Select(e => (string)e!))
        {
            var tracked = Git.Run(wtRoot, "cat-file", "-e", $"{from}:{prefix}{file}").Ok;
            var r = tracked
                ? Git.Run(wtRoot, "diff", "--relative", "--no-color", "--no-ext-diff", from, "--", file)
                : File.Exists(Path.Combine(wtRoot, file)) ? Git.Run(wtRoot, "diff", "--no-index", "--no-color", "--no-ext-diff", "--", "/dev/null", file) : null;
            // --no-index exits 1 when the files differ, which they always do here.
            if (r is { Exit: 0 or 1 }) sb.Append(r.Out);
        }
        return sb.ToString();
    }

    /// <summary>What the driver reads while a review is due: run the reviewer, read-only in the worktree, under its caps.</summary>
    static JsonObject ReviewStep(StangentRepo repo, FixPaths paths, JsonObject state, string status)
    {
        var std = (JsonObject)state["standards"]!;
        var step = Step(repo, paths, state, status);
        step["next"] = new JsonObject
        {
            ["action"] = "review", ["agent"] = Reviewer, ["schema"] = SkillReview.OutputSchema,
            ["input"] = (string)std["input"]!, ["output"] = paths.Relative(SkillReview.OutputPath(StandardsDir(paths))),
            ["limits"] = ReviewLimits(paths, state),
        };
        return step;
    }

    /// <summary>The reviewer's limits (D443's): Read, Grep and Glob inside the worktree, never stangent's folder or git's;
    /// 20 turns; its cap. It reads the fixer's edits where they are, uncommitted.</summary>
    public static JsonObject ReviewLimits(FixPaths paths, JsonObject state)
    {
        var wt = ClaudeRules.Absolute(WorktreeRoot(paths, state));
        var gitRoot = ClaudeRules.Absolute(paths.Worktree);
        return new JsonObject
        {
            ["cwd"] = WorktreeRoot(paths, state),
            ["tools"] = "Read,Grep,Glob",
            ["allowedTools"] = new JsonArray($"Read({wt}/**)"),
            ["disallowedTools"] = new JsonArray($"Read({wt}/.stangent/**)", $"Read({gitRoot}/.git/**)"),
            ["permissionMode"] = "dontAsk", ["maxTurns"] = SkillReview.MaxTurns, ["maxBudgetUsd"] = ReviewBudget(state),
        };
    }

    /// <summary>
    /// <c>fix standards</c>: the reviewer's call just ended. Its cost is recorded against the cap, then code checks its
    /// findings (D443's check, one retry for the reviewer). Kept findings fail the check and go back to the fixer, as any
    /// failed check does; none passes it, and the run goes on as when every check passed.
    /// </summary>
    public static async Task<JsonObject> StandardsAsync(StangentRepo repo, string key, JsonNode? claudeResult, ICommandRunner runner, CancellationToken ct = default)
    {
        var paths = FixPaths.For(repo.Root, key);
        var state = LoadOrFail(paths);
        if ((string?)state["stop"]?["reason"] != "in-progress") return Step(repo, paths, state, (string)state["stop"]!["reason"]!);
        if (state["standards"] is not JsonObject std)
            throw new StangentException("no_review", $"{key} has no standards review due: `stangent fix check {key}` starts one once every other check passed.", ExitCodes.Usage);
        if (claudeResult is not JsonObject result)
            throw new StangentException("usage", "fix standards needs --usage <Claude Code's JSON result for the reviewer's call, with the driver's rounds>: its cost counts against the ticket's cap.", ExitCodes.Usage);
        var round = (int)std["round"]!;
        var usage = Usage.FromClaudeResult(result);
        var turns = result["rounds"] is JsonValue rv && rv.TryGetValue<int>(out var n) ? n : (int?)result["num_turns"] ?? 0;
        if (state["reviews"] is not JsonArray reviews) state["reviews"] = reviews = [];
        reviews.Add(new JsonObject
        {
            ["call"] = reviews.Count + 1, ["round"] = round, ["slice"] = IsFeature(state) ? (int?)state["slice"] : null,
            ["turns"] = turns, ["costUsd"] = usage.CostUsd,
            ["inputTokens"] = usage.InputTokens + usage.CacheReadTokens + usage.CacheWriteTokens, ["outputTokens"] = usage.OutputTokens,
            ["ended"] = (string?)result["subtype"], ["model"] = usage.Run is { Model: not RunSettings.UnknownValue } rs ? rs.Model : usage.Model,
            ["effort"] = usage.Run is { Effort: not RunSettings.UnknownValue } re ? re.Effort : null,
        });

        var dir = StandardsDir(paths);
        var subtype = (string?)result["subtype"] ?? "";
        // The call itself failed (an outage, no login), not at its own cap: nothing to check, so the change wasn't reviewed.
        var callFailed = result["is_error"] is JsonValue ie && ie.TryGetValue<bool>(out var isError) && isError
            && !subtype.Contains("max_turns", StringComparison.Ordinal) && !subtype.Contains("budget", StringComparison.Ordinal);
        var report = callFailed ? new JsonObject { ["run"] = "call-failed" } : SkillReview.CheckIn(repo.Root, WorktreeRoot(paths, state), dir, usage).Result;
        var run = (string?)report["run"];
        // Checked already (fix.json not saved after, so this call came again): its kept findings are on file.
        if (run == "checked" && report["findings"] is null && PageRun.LoadJson(Path.Combine(dir, "findings.json")) is JsonObject saved) report = saved;
        var problems = (report["problems"] as JsonArray ?? []).Select(p => (string)p!).ToList();
        CheckResult check;
        if (run == "retry" && Left(state) >= 0.01)
        {
            // The reviewer's one retry (D443): its input again, its previous answer and what code found wrong with it.
            var retry = Path.Combine(dir, "input-retry.md");
            var previous = File.Exists(SkillReview.PreviousPath(dir)) ? File.ReadAllText(SkillReview.PreviousPath(dir)).Trim() : "";
            File.WriteAllText(retry, File.ReadAllText(SkillReview.InputPath(dir)).TrimEnd('\n')
                + $"\n\n# Your previous attempt\n\n```json\n{(previous.Length == 0 ? "(no answer)" : previous)}\n```\n\n"
                + File.ReadAllText(SkillReview.FeedbackPath(dir)));
            std["input"] = paths.Relative(retry);
            Save(paths, state);
            return ReviewStep(repo, paths, state, "review-retry");
        }
        if (callFailed)
            check = NotChecked($"the reviewer's call failed ({Short((string?)result["result"] ?? (subtype.Length > 0 ? subtype : "no result"))}), so the change wasn't reviewed");
        else if (run == "retry")
            check = NotChecked("the reviewer's answer failed code's check and nothing is left of the cap for its one retry", string.Join('\n', problems));
        else if (run != "checked")
            check = NotChecked("the reviewer gave no usable answer, after its one retry", string.Join('\n', problems));
        else
        {
            var findings = report["findings"]!.AsArray().OfType<JsonObject>().ToList();
            check = findings.Count == 0
                ? new("standards", "passed", $"the reviewer found no added line breaking the repo's {std["ruleFiles"]!.AsArray().Count} rule file(s){Dropped(report)}", StandardsOutput(std, findings, report))
                : new("standards", "failed", $"{findings.Count} added line(s) break the repo's rules: `{findings[0]["at"]}` breaks \"{Short((string)findings[0]["rule"]!)}\" ({findings[0]["ruleFile"]})", StandardsOutput(std, findings, report));
        }

        var standardsRuns = state["standardsRuns"] as JsonArray ?? [];
        state["standardsRuns"] = standardsRuns;
        standardsRuns.Add(new JsonObject
        {
            ["round"] = round, ["slice"] = IsFeature(state) ? (int?)state["slice"] : null, ["result"] = check.Result,
            ["ruleFiles"] = std["ruleFiles"]!.DeepClone(),
            ["findings"] = run == "checked" ? (report["findings"]?.DeepClone() ?? new JsonArray()) : new JsonArray(),
            ["dropped"] = (report["dropped"] as JsonArray)?.DeepClone() ?? new JsonArray(),
        });
        Directory.CreateDirectory(paths.Checks);
        RecordCheck(paths, state, round, (int)std["index"]!, check);
        state.Remove("standards");
        // The round's other checks all passed, test reach among them: the run ends or goes on as it would have.
        var reach = state["checks"]!.AsArray().OfType<JsonObject>().LastOrDefault(c => (string?)c["name"] == "test-reach" && (int?)c["round"] == round);
        var reached = new CheckResult("test-reach", (string?)reach?["result"] ?? "not-checked", (string?)reach?["summary"] ?? "", "");
        var plan = File.Exists(paths.Output) ? File.ReadAllText(paths.Output) : "";
        return await Finish(repo, paths, state, round, check.Failed ? check : null, reached, check, plan, runner, ct);
    }

    static string Dropped(JsonObject report) =>
        report["dropped"] is JsonArray { Count: > 0 } d ? $" ({d.Count} finding(s) dropped by code's check)" : "";

    /// <summary>The check's output, which is also what the fixer reads on its retry: each kept finding with the rule, where
    /// it is and why; the findings code dropped; who judged and what code checked (D442 (2)).</summary>
    static string StandardsOutput(JsonObject std, List<JsonObject> findings, JsonObject report)
    {
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"Checked {std["addedLines"]} added line(s) in {std["files"]} file(s) against the repo's committed rule files: ")
          .Append(string.Join(", ", std["ruleFiles"]!.AsArray().Select(r => (string)r!))).Append(".\n")
          .Append("Whether a line breaks a rule is the reviewer agent's judgment (stangent-skill-reviewer); code checked each finding kept here: its rule quoted word for word from a rule file, its line one the change adds and holding the quoted code (D442 (2)).\n");
        if (findings.Count > 0)
            sb.Append("Change the code so each line follows its rule (the rule files aren't yours to edit), keeping the tests passing.\n");
        var i = 0;
        foreach (var f in findings)
            sb.Append(CultureInfo.InvariantCulture, $"\n{++i}. `{f["at"]}` breaks the rule in {f["ruleFile"]}:\n   \"{f["rule"]}\"\n   the line: {f["code"]}\n   why: {f["why"]}\n");
        if (report["dropped"] is JsonArray { Count: > 0 } dropped)
        {
            sb.Append("\nDropped by code's check (not counted):\n");
            foreach (var d in dropped) sb.Append("- ").Append((string)d!).Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>One check's result: its output file (named per slice for a feature) and its line on the run.</summary>
    static void RecordCheck(FixPaths paths, JsonObject state, int round, int index, CheckResult c)
    {
        var file = Path.Combine(paths.Checks, $"{(IsFeature(state) ? $"slice-{state["slice"]}-" : "")}round-{round}-{index}-{c.Name}.txt");
        File.WriteAllText(file, c.Output);
        state["checks"]!.AsArray().Add(new JsonObject { ["round"] = round, ["name"] = c.Name, ["result"] = c.Result, ["summary"] = c.Summary, ["output"] = paths.Relative(file) });
    }

    /// <summary>"every check passed", with what wasn't checked (test reach, standards) said.</summary>
    static string Passed(CheckResult reached, CheckResult? standards) =>
        "every check passed"
        + (reached.Result == "passed" ? "" : $"; test reach not checked: {reached.Summary}")
        + (standards is { Result: "not-checked" } s ? $"; standards not checked: {s.Summary}" : "");
}
