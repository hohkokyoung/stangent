using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Spec.Pages;
using Stangent.Tickets.Proof;

namespace Stangent.Tickets.Fix;

/// <summary>
/// D461: a second look after green. Once every code check of a round passed, the fixer gets one more short call of its
/// own: its change as a diff, and every place on the bundle's value path (D458) its change didn't touch. For each place it
/// answers <c>fixed</c> (it changed that place now, the same flaw) or <c>not-same</c> (why, and a line quoted from that
/// place's code). Code checks every place answered once, a <c>fixed</c> place's lines now differ from the base, a
/// <c>not-same</c> line is word for word inside that place's lines at the base. One retry for the look. Edits are checked
/// again by every code check; edits that fail one are put back and the green fix stands. A look that still answers badly
/// is recorded as not checked: it never turns a green fix red. Then the standards check, as before.
/// </summary>
public static partial class FixLoop
{
    public const string LookSchema = "second-look-output.v1.json";
    public const int LookTurns = 15;
    public const double LookUsd = 0.50;

    static string LookDir(FixPaths paths) => Path.Combine(paths.Dir, "look");
    static string LookInput(FixPaths paths) => Path.Combine(LookDir(paths), "input.md");
    static string LookOutput(FixPaths paths) => Path.Combine(LookDir(paths), "output.json");
    static string LookBefore(FixPaths paths) => Path.Combine(LookDir(paths), "before");

    static double LooksUsd(JsonObject state) => (state["looks"] as JsonArray ?? []).Sum(c => (double)c!["costUsd"]!);

    /// <summary>The look's cap: its own $0.50 for both its attempts, never more than what's left of the ticket's or slice's cap.</summary>
    static double LookLeft(JsonObject state) => Math.Min(LookUsd - ((double?)state["look"]?["spent"] ?? 0), Left(state));

    static double LookBudget(JsonObject state) => Math.Round(Math.Max(0.01, LookLeft(state)), 4);

    static int LookSlice(JsonObject state) => IsFeature(state) ? (int?)state["slice"] ?? 1 : 0;

    /// <summary>
    /// Every code check passed: the look is prepared and null returned (the fixer looks next), or the check's result when
    /// no look is needed or possible. Once per run (a feature's: per slice).
    /// </summary>
    static CheckResult? BeginLook(StangentRepo repo, FixPaths paths, JsonObject state, int round, int index)
    {
        static CheckResult Skipped(string why) => new("second-look", "skipped", why, "");
        if ((state["looked"] as JsonArray ?? []).Any(x => (int)x! == LookSlice(state))) return Skipped("taken already on this run");
        if ((string?)state["context"] == "ticket") return Skipped("`--context ticket` gets no value path (D459 (5))");
        var bundle = PageRun.LoadJson(new TicketPaths(repo.Root, paths.Key).BundleJson) as JsonObject;
        var places = bundle is null ? [] : TicketBundle.Places(bundle);
        if (places.Count == 0) return Skipped("the bundle lists no place the ticket's value goes (D458)");
        var untouched = places.Where(p => !Touched(paths, state, p)).ToList();
        if (untouched.Count == 0) return Skipped($"the change touched every place on the value path ({places.Count})");
        if (Left(state) < 0.01) return new("second-look", "not-checked", $"nothing is left of the {(IsFeature(state) ? "slice's" : "ticket's")} cap for the second look", "");

        // What the fix left, to put back if the look's edits fail a check.
        var wtRoot = WorktreeRoot(paths, state);
        var before = LookBefore(paths);
        if (Directory.Exists(before)) Directory.Delete(before, recursive: true);
        Directory.CreateDirectory(before);
        var edited = Edited(paths, state);
        foreach (var f in edited.Where(f => File.Exists(Path.Combine(wtRoot, f))))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(before, f))!);
            File.Copy(Path.Combine(wtRoot, f), Path.Combine(before, f), overwrite: true);
        }
        state["look"] = new JsonObject
        {
            ["round"] = round, ["index"] = index, ["attempt"] = 1,
            ["places"] = new JsonArray([.. untouched.Select(p => p.DeepClone())]),
            ["edited"] = new JsonArray([.. edited.Select(e => (JsonNode)e)]),
            ["stateEdited"] = (state["edited"] as JsonArray)?.DeepClone(), ["statePlan"] = state["plan"]?.DeepClone(),
            ["output"] = File.Exists(paths.Output) ? File.ReadAllText(paths.Output) : "",
            ["taskPlan"] = File.Exists(paths.Plan) ? File.ReadAllText(paths.Plan) : null,
        };
        WriteLookInput(paths, state, null);
        return null;
    }

    /// <summary>Whether the change, against the commit the round started from, overlaps the place's lines at the base.</summary>
    static bool Touched(FixPaths paths, JsonObject state, JsonObject place)
    {
        if ((string?)place["file"] is not { Length: > 0 } file || (int?)place["line"] is not > 0) return false;
        var line = (int)place["line"]!;
        var end = Math.Max(line, (int?)place["endLine"] ?? line);
        var r = Git.Run(WorktreeRoot(paths, state), "diff", "-U0", "--relative", "--no-color", "--no-ext-diff", (string)state["testCommit"]!, "--", file);
        if (!r.Ok) return false;
        foreach (Match m in Hunk().Matches(r.Out))
        {
            var from = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var count = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 1;
            // A pure insertion (count 0) sits after line `from`: it touches the place when it lands inside its lines.
            var (a, b) = count == 0 ? (from + 1, from) : (from, from + count - 1);
            if (count == 0 ? a > line && a <= end : a <= end && b >= line) return true;
        }
        return false;
    }

    [GeneratedRegex(@"^@@ -(\d+)(?:,(\d+))? \+\d+(?:,\d+)? @@", RegexOptions.Multiline)]
    private static partial Regex Hunk();

    static void WriteLookInput(FixPaths paths, JsonObject state, string? retry)
    {
        var look = (JsonObject)state["look"]!;
        var sb = new StringBuilder("# Instructions\n\n").Append(AiStep.Instructions("second-look.md"));
        sb.Append("\n# Output schema\n\n```json\n").Append(SchemaRegistry.EmbeddedText(LookSchema).TrimEnd('\n')).Append("\n```\n\n");
        // D465: what a change's reason may cite, so the look can give one code accepts (D464 lost two right fixes to "SONB-15").
        var pulled = TicketPull.LoadOrFail(paths.Root, paths.Key);
        sb.Append($"# The ticket: {paths.Key}\n\n");
        if (pulled["bug"] is JsonObject bug)
            foreach (var part in TicketPull.BugParts)
                sb.Append($"- **{part}:** {((string?)bug[part] is { } v ? v.Replace("\n", "\n  ") : "_not given_")}\n");
        sb.Append('\n');
        foreach (var (where, text) in TicketText.From(pulled).Prose) sb.Append($"## {where}\n\n````text\n{text}\n````\n\n");
        sb.Append(IsFeature(state) ? "# The acceptance tests your fix turns green\n\n" : "# The failing test your fix turns green\n\n");
        foreach (var t in CurrentTests(state)) sb.Append($"- `{t.Name}` in `{t.File}`\n");
        sb.Append('\n');
        sb.Append($"# Your change ({paths.Key})\n\nPassing every check, uncommitted in your current folder:\n\n```diff\n{Tail(FixDiff(paths, state), 12000)}\n```\n\n");
        sb.Append("# The places to look at\n\nWhere the ticket's value may go (🟡: the graph records calls, not which argument carries what) and your change didn't touch. Answer each.\n\n");
        sb.Append("| place | where | how the value gets there | leaves the app here |\n|---|---|---|---|\n");
        foreach (var p in look["places"]!.AsArray().OfType<JsonObject>())
        {
            var where = p["file"] is null ? "" : $"`{p["file"]}` lines {p["line"]}–{Math.Max((int?)p["line"] ?? 0, (int?)p["endLine"] ?? 0)}";
            sb.Append($"| {p["id"]} `{p["name"]}` | {where} | {((string)p["how"]!).Replace("|", "\\|")} | {string.Join("; ", p["leaves"]!.AsArray().Select(l => (string)l!)).Replace("|", "\\|")} |\n");
        }
        var targets = Targets(paths, state);
        sb.Append("\n# Where you work\n\nYour current folder is the worktree, with your fix in it.\n\n| what | command |\n|---|---|\n");
        foreach (var build in targets.Select(t => t.BuildCommand).OfType<string>().Distinct(StringComparer.Ordinal)) sb.Append($"| build | `{build}` |\n");
        foreach (var c in targets.SelectMany(TestCommands).Distinct(StringComparer.Ordinal)) sb.Append($"| run tests | `{c} …` |\n");
        sb.Append($"\n# Your limits\n\n- At most {LookTurns} turns and ${LookBudget(state):0.##} for this look.\n");
        sb.Append($"- Edit only files in your current folder; never the {(IsFeature(state) ? "acceptance tests" : "failing test")}, `.stangent/`, `.git/` or `stangent.yaml`. Don't commit.\n");
        if (retry is not null) sb.Append("\n# Your previous answer (retry)\n\nAny edits are still in your folder: list every file you've edited on this look, on either try, in `changes` again. Code refused the answer:\n\n").Append(retry).Append('\n');
        Directory.CreateDirectory(LookDir(paths));
        File.WriteAllText(LookInput(paths), sb.ToString());
    }

    /// <summary>What the driver reads while a look is due: run the fixer on the look's input, with its own caps.</summary>
    static JsonObject LookStep(StangentRepo repo, FixPaths paths, JsonObject state, string status)
    {
        var step = Step(repo, paths, state, status);
        var limits = Limits(paths, state);
        limits["maxTurns"] = LookTurns;
        limits["maxBudgetUsd"] = LookBudget(state);
        step["next"] = new JsonObject
        {
            ["action"] = "look", ["agent"] = Agent, ["schema"] = LookSchema,
            ["input"] = paths.Relative(LookInput(paths)), ["output"] = paths.Relative(LookOutput(paths)), ["limits"] = limits,
        };
        return step;
    }

    /// <summary>
    /// D461 (3): what's wrong with the look's answers. Every place answered once; <c>fixed</c> only where the place's lines
    /// now differ from the base (<paramref name="touchedNow"/>); <c>not-same</c> with a line, for a place with a file, equal
    /// word for word (spacing aside) to a whole line among the place's lines at the base (<paramref name="baseLines"/>), at
    /// least 6 characters that aren't spaces, so a lone brace or a bare keyword can't pass. Lines that can't be read (null)
    /// aren't checked.
    /// </summary>
    internal static List<string> LookProblems(JsonObject? output, IReadOnlyList<JsonObject> places, Func<JsonObject, bool> touchedNow, Func<JsonObject, IReadOnlyList<string>?> baseLines)
    {
        var errors = new List<string>();
        if (output?["places"] is not JsonArray answers) return ["no answer: give `places`, one entry for every place in your input"];
        var byId = places.ToDictionary(p => (string)p["id"]!, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var i = 0;
        foreach (var a in answers.OfType<JsonObject>())
        {
            var id = (string?)a["place"] ?? "";
            var at = $"places[{i++}] ({id})";
            if (!byId.TryGetValue(id, out var p)) { errors.Add($"{at}: there's no place {id} in your input"); continue; }
            if (!seen.Add(id)) { errors.Add($"{at}: answered twice; answer each place once"); continue; }
            var where = p["file"] is null ? "" : $" (`{p["file"]}` lines {p["line"]}–{Math.Max((int?)p["line"] ?? 0, (int?)p["endLine"] ?? 0)})";
            if ((string?)a["answer"] == "fixed")
            {
                if (p["file"] is not null && !touchedNow(p)) errors.Add($"{at}: answered `fixed`, but `{p["name"]}`'s lines{where} are as they were: change them, or answer `not-same`");
                continue;
            }
            if (p["file"] is null) continue;
            var quoted = Squash((string?)a["line"] ?? "");
            if (quoted.Length == 0) { errors.Add($"{at}: `not-same` needs `line`, one line of `{p["name"]}`'s code{where} copied word for word, that shows it doesn't have the flaw"); continue; }
            if (quoted.Count(c => !char.IsWhiteSpace(c)) < 6) { errors.Add($"{at}: the line \"{a["line"]}\" is too short to show anything: quote a line of code that shows the place doesn't have the flaw"); continue; }
            var lines = baseLines(p);
            if (lines is not null && !lines.Any(l => Squash(l) == quoted))
                errors.Add($"{at}: the line \"{Short((string)a["line"]!)}\" isn't in `{p["name"]}`'s lines{where}: open the place and quote its own code");
        }
        foreach (var p in places.Where(p => !seen.Contains((string)p["id"]!)))
            errors.Add($"the place {p["id"]} `{p["name"]}` isn't answered: fix it if it has the same flaw, or answer `not-same` with a line of its code (D461)");
        return errors;
    }

    static string Squash(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    /// <summary>A place's lines in its file at the commit the round started from; null when that can't be read.</summary>
    static IReadOnlyList<string>? BaseLines(FixPaths paths, JsonObject state, JsonObject place)
    {
        var prefix = (string?)state["prefix"] ?? "";
        var r = Git.Run(paths.Worktree, "show", $"{(string)state["testCommit"]!}:{prefix}{place["file"]}");
        if (!r.Ok) return null;
        var all = r.Out.Replace("\r\n", "\n").Split('\n');
        var from = Math.Max(1, (int?)place["line"] ?? 1);
        var to = Math.Min(all.Length, Math.Max(from, (int?)place["endLine"] ?? from));
        return from > all.Length ? [] : all[(from - 1)..to];
    }

    /// <summary>
    /// <c>fix look</c>: the second look's call just ended. Its cost is recorded against the cap; code checks its answers (one
    /// retry); edits are checked again by every code check and put back if one fails. Then the standards check and the end
    /// of the round, as when every check passed.
    /// </summary>
    public static async Task<JsonObject> LookAsync(StangentRepo repo, string key, JsonNode? claudeResult, ICommandRunner runner, GraphRebuild rebuild, CancellationToken ct = default)
    {
        var paths = FixPaths.For(repo.Root, key);
        var state = LoadOrFail(paths);
        if ((string?)state["stop"]?["reason"] != "in-progress") return Step(repo, paths, state, (string)state["stop"]!["reason"]!);
        if (state["look"] is not JsonObject look)
            throw new StangentException("no_look", $"{key} has no second look due: `stangent fix check {key}` starts one once every code check passed (D461).", ExitCodes.Usage);
        if (claudeResult is not JsonObject result)
            throw new StangentException("usage", "fix look needs --usage <Claude Code's JSON result for the look's call, with the driver's rounds>: its cost counts against the ticket's cap.", ExitCodes.Usage);
        var round = (int)look["round"]!;
        var index = (int)look["index"]!;
        var usage = Usage.FromClaudeResult(result);
        var subtype = (string?)result["subtype"] ?? "";
        var turns = result["rounds"] is JsonValue rv && rv.TryGetValue<int>(out var n) ? n : (int?)result["num_turns"] ?? 0;
        if (state["looks"] is not JsonArray looks) state["looks"] = looks = [];
        look["spent"] = ((double?)look["spent"] ?? 0) + usage.CostUsd;
        looks.Add(new JsonObject
        {
            ["call"] = looks.Count + 1, ["round"] = round, ["slice"] = IsFeature(state) ? (int?)state["slice"] : null,
            ["turns"] = turns, ["costUsd"] = usage.CostUsd,
            ["inputTokens"] = usage.InputTokens + usage.CacheReadTokens + usage.CacheWriteTokens, ["outputTokens"] = usage.OutputTokens,
            ["ended"] = subtype, ["model"] = usage.Run is { Model: not RunSettings.UnknownValue } rs ? rs.Model : usage.Model,
            ["effort"] = usage.Run is { Effort: not RunSettings.UnknownValue } re ? re.Effort : null,
        });

        var places = look["places"]!.AsArray().OfType<JsonObject>().ToList();
        var atCap = subtype.Contains("max_turns", StringComparison.Ordinal) || subtype.Contains("budget", StringComparison.Ordinal);
        var callFailed = result["is_error"] is JsonValue ie && ie.TryGetValue<bool>(out var isError) && isError && !atCap;
        JsonObject? output = null;
        var raw = File.Exists(LookOutput(paths)) ? File.ReadAllText(LookOutput(paths)) : "";
        try { output = raw.Trim().Length > 0 ? JsonNode.Parse(raw) as JsonObject : null; } catch (JsonException) { }
        var problems = new List<string>();
        if (output is not null) problems.AddRange(SchemaRegistry.Embedded.Validate(LookSchema, output.ToJsonString()));
        if (problems.Count == 0)
            problems.AddRange(LookProblems(output, places, p => Touched(paths, state, p), p => BaseLines(paths, state, p)));

        CheckResult check;
        var reverted = false;
        var extra = new List<CheckResult>();
        if (callFailed || atCap || Spent(state) > (double)state["capUsd"]! + 0.005 || (IsFeature(state) && SliceLeft(state) < -0.005))
        {
            reverted = PutBack(paths, state, look);
            check = new("second-look", "not-checked", callFailed ? $"the look's call failed ({Short((string?)result["result"] ?? (subtype.Length > 0 ? subtype : "no result"))})"
                : $"the look stopped at its cap ({(subtype.Length > 0 ? subtype : $"${usage.CostUsd:0.##}")}){(reverted ? "; its edits were put back" : "")}", raw);
        }
        else if (problems.Count > 0 && (int)look["attempt"]! == 1 && LookLeft(state) >= 0.01)
        {
            look["attempt"] = 2;
            WriteLookInput(paths, state, string.Join('\n', problems.Select(p => $"- {p}")) + $"\n\nYour answer was:\n\n```json\n{(raw.Trim().Length == 0 ? "(no answer)" : Tail(raw, RetryChars))}\n```\n");
            if (File.Exists(LookOutput(paths))) File.Delete(LookOutput(paths));
            Save(paths, state);
            return LookStep(repo, paths, state, "look-retry");
        }
        else if (problems.Count > 0)
        {
            reverted = PutBack(paths, state, look);
            check = new("second-look", "not-checked", $"the look's answers failed code's check after its retry: {Short(problems[0])}{(reverted ? "; its edits were put back" : "")}", string.Join('\n', problems));
        }
        else
        {
            var answers = output!["places"]!.AsArray().OfType<JsonObject>().ToList();
            var fixedCount = answers.Count(a => (string?)a["answer"] == "fixed");
            var changed = LookChanged(paths, state, look);
            var summary = $"{places.Count} place(s) looked at: {fixedCount} fixed, {answers.Count - fixedCount} not the same flaw";
            if (changed.Count == 0) check = new("second-look", "passed", summary, LookOutputText(places, answers));
            else
            {
                // The look edited code: its files join the plan, and every code check runs again.
                var plan = JsonNode.Parse((string)look["output"]!) as JsonObject ?? new JsonObject { ["changes"] = new JsonArray() };
                foreach (var c in (output["changes"] as JsonArray ?? []).OfType<JsonObject>()) plan["changes"]!.AsArray().Add(c.DeepClone());
                var merged = plan.ToJsonString();
                File.WriteAllText(paths.Output, merged);
                extra = await RunChecks(repo, paths, state, merged, plan, runner, rebuild, ct);
                var broke = extra.FirstOrDefault(c => c.Failed);
                if (broke is null) check = new("second-look", "passed", $"{summary}; its edits to {string.Join(", ", changed.Select(c => $"`{c}`"))} passed every check again", LookOutputText(places, answers));
                else if ((int)look["attempt"]! == 1 && LookLeft(state) >= 0.01)
                {
                    // D463 (1): the look's one retry, with the check its edits failed; the edits stay, the fix's records go back.
                    RestoreRecords(paths, state, look);
                    look["attempt"] = 2;
                    WriteLookInput(paths, state, $"- **{broke.Name}**: your edits failed it: {broke.Summary}\n\n````text\n{Tail(broke.Output, RetryChars)}\n````\n\nYour answer was:\n\n```json\n{Tail(raw, RetryChars)}\n```\n");
                    if (File.Exists(LookOutput(paths))) File.Delete(LookOutput(paths));
                    Save(paths, state);
                    return LookStep(repo, paths, state, "look-retry");
                }
                else
                {
                    reverted = PutBack(paths, state, look);
                    check = new("second-look", "not-checked", $"{summary}, but its edits failed the {broke.Name} check ({Short(broke.Summary)}): put back, the first fix stands", LookOutputText(places, answers) + "\n" + broke.Output);
                    extra = [];   // the first fix's checks stand as recorded
                }
            }
        }

        Directory.CreateDirectory(paths.Checks);
        RecordCheck(paths, state, round, index, check);
        for (var i = 0; i < extra.Count; i++) RecordCheck(paths, state, round, index + 1 + i, extra[i]);
        if (state["lookRuns"] is not JsonArray runs) state["lookRuns"] = runs = [];
        runs.Add(new JsonObject
        {
            ["round"] = round, ["slice"] = IsFeature(state) ? (int?)state["slice"] : null, ["result"] = check.Result, ["reverted"] = reverted,
            ["places"] = new JsonArray([.. places.Select(p =>
            {
                var a = (output?["places"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(x => (string?)x["place"] == (string)p["id"]!);
                return (JsonNode)new JsonObject
                {
                    ["id"] = (string)p["id"]!, ["name"] = (string)p["name"]!, ["answer"] = (string?)a?["answer"], ["why"] = (string?)a?["why"], ["line"] = (string?)a?["line"],
                };
            })]),
        });
        if (state["looked"] is not JsonArray looked) state["looked"] = looked = [];
        looked.Add(LookSlice(state));
        state.Remove("look");
        var reach = state["checks"]!.AsArray().OfType<JsonObject>().LastOrDefault(c => (string?)c["name"] == "test-reach" && (int?)c["round"] == round);
        var reached = new CheckResult("test-reach", (string?)reach?["result"] ?? "not-checked", (string?)reach?["summary"] ?? "", "");
        return await AfterChecks(repo, paths, state, round, index + 1 + extra.Count, reached, File.Exists(paths.Output) ? File.ReadAllText(paths.Output) : "", runner, ct);
    }

    static string LookOutputText(List<JsonObject> places, List<JsonObject> answers)
    {
        var sb = new StringBuilder("The fixer's second look (D461): each place the value may go that the fix didn't touch, with its answer. Whether a place has the same flaw is the fixer's judgment; code checked each answer (a `fixed` place's lines changed, a `not-same` line quoted from the place's own code).\n\n");
        foreach (var p in places)
        {
            var a = answers.First(x => (string?)x["place"] == (string)p["id"]!);
            sb.Append($"- {p["id"]} `{p["name"]}`: {a["answer"]}: {a["why"]}{((string?)a["line"] is { } l ? $" (`{l.Trim()}`)" : "")}\n");
        }
        return sb.ToString();
    }

    /// <summary>The files the look changed: edited now but not before it, or no longer as the fix left them.</summary>
    static List<string> LookChanged(FixPaths paths, JsonObject state, JsonObject look)
    {
        var wtRoot = WorktreeRoot(paths, state);
        var before = look["edited"]!.AsArray().Select(e => (string)e!).ToHashSet(StringComparer.Ordinal);
        var now = Edited(paths, state);
        var changed = new List<string>();
        foreach (var f in now.Union(before).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var saved = Path.Combine(LookBefore(paths), f);
            var current = Path.Combine(wtRoot, f);
            var same = File.Exists(saved) == File.Exists(current) && (!File.Exists(saved) || File.ReadAllBytes(saved).AsSpan().SequenceEqual(File.ReadAllBytes(current)));
            if (!before.Contains(f) ? now.Contains(f) : !same) changed.Add(f);
        }
        return changed;
    }

    /// <summary>The look's edits undone: each file as the fix left it, a file only the look touched back to the commit (or
    /// removed when new), and the fix's plan and edited list as they were. True when anything was put back.</summary>
    static bool PutBack(FixPaths paths, JsonObject state, JsonObject look)
    {
        var changed = LookChanged(paths, state, look);
        var wtRoot = WorktreeRoot(paths, state);
        var prefix = (string?)state["prefix"] ?? "";
        var before = look["edited"]!.AsArray().Select(e => (string)e!).ToHashSet(StringComparer.Ordinal);
        foreach (var f in changed)
        {
            var saved = Path.Combine(LookBefore(paths), f);
            var current = Path.Combine(wtRoot, f);
            if (File.Exists(saved)) { Directory.CreateDirectory(Path.GetDirectoryName(current)!); File.Copy(saved, current, overwrite: true); }
            // The fix had deleted it: deleted again. Only the look touched it: back to the commit, or gone when the look made it.
            else if (before.Contains(f)) { if (File.Exists(current)) File.Delete(current); }
            else if (Git.Run(paths.Worktree, "cat-file", "-e", $"HEAD:{prefix}{f}").Ok) Git.Must(paths.Worktree, "checkout", "HEAD", "--", prefix + f);
            else if (File.Exists(current)) File.Delete(current);
        }
        RestoreRecords(paths, state, look);
        return changed.Count > 0;
    }

    /// <summary>The fix's plan, task plan and edited list as the first fix left them (the worktree untouched).</summary>
    static void RestoreRecords(FixPaths paths, JsonObject state, JsonObject look)
    {
        File.WriteAllText(paths.Output, (string)look["output"]!);
        if ((string?)look["taskPlan"] is { } taskPlan) File.WriteAllText(paths.Plan, taskPlan);
        if (look["stateEdited"] is JsonArray edited) state["edited"] = edited.DeepClone();
        if (look["statePlan"] is JsonNode plan) state["plan"] = plan.DeepClone();
    }
}
