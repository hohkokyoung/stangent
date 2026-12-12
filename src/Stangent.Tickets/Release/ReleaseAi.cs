using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Spec.Pages;
using Stangent.Tickets.Proof;
using Stangent.Tickets.Review;

namespace Stangent.Tickets.Release;

/// <summary>
/// Phase 7b layer 5 (D628, D629, D614 (4), D561, D647): a release's AI steps, each in D60's three parts: a <c>stangent
/// release</c> command prepares the input and hands the driver (<c>plugin/scripts/release-run.sh</c>) a step, the agent writes
/// its answer, <c>release ai-check</c> checks it by code. Three kinds: advice at a choice (a plan's dependency findings, a
/// conflict), the words (each ticket's before → after once built, D561's check), and the rewrite (<see cref="ReleaseRewrite"/>).
/// Every call of one release goes on one ledger under one cap (D126): <c>--max-cost</c>, else <c>release.maxCost</c>; none
/// chosen, no AI step runs and no rewrite is offered.
/// </summary>
public static partial class ReleaseAi
{
    public const string Adviser = "stangent-release-adviser";
    public const string Adapter = "stangent-release-adapter";
    public const string AdviserSchema = "release-adviser-output.v1.json";
    public const string AdapterSchema = "release-adapter-output.v1.json";
    /// <summary>Each call at most this, never more than what's left of the cap (D647 (2)).</summary>
    public const double AdviceUsd = 0.15, WordsUsd = PrExplain.PartUsd, RewriteUsd = 1.0;
    public const int ReadTurns = 20, RewriteTurns = 40;
    public const string NoCap = "no cost limit set";
    public const string NoCapHint = "no cost limit set (`--max-cost`, or `release.maxCost` in stangent.yaml)";
    const string StepFile = "step.json", LedgerFile = "ledger.json", CurrentFile = "current.json";
    const string InputFile = PrExplain.InputFile, OutputFile = PrExplain.OutputFile, ResultFile = PrExplain.ResultFile;
    static readonly StringComparer O = StringComparer.Ordinal;

    // ---- the release's ledger and cap ---------------------------------------------------------------------------------

    /// <summary>One release, from its first plan to its last word: the source's and target's commits and the tickets asked for.</summary>
    public static string Id(string source, string target, IEnumerable<string> keys) =>
        CanonicalJson.Hash(string.Join('\0', [source, target, .. keys.Order(O)]))[..16];

    public static string IdOf(JsonObject plan) => Id((string)plan["source"]!["commit"]!, (string)plan["target"]!["commit"]!,
        plan["keys"]!.AsArray().Select(k => (string)k!));

    /// <summary>The build's ledger id: the one <c>release build</c> wrote, else from its plan, else from its tickets.</summary>
    public static string IdOfState(JsonObject state) => (string?)state["ai"]?["id"]
        ?? (state["plan"] is JsonObject plan ? IdOf(plan)
            : Id((string)state["source"]!["commit"]!, (string)state["target"]!["commit"]!, state["tickets"]!.AsArray().Select(t => (string)t!["key"]!)));

    static string Root(string root) => Path.Combine(root, ".stangent", "releases", "ai");
    public static string Dir(string root, string id) => Path.Combine(Root(root), id);
    static string StepDir(string dir, string name) => Path.Combine(dir, "steps", name);
    static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    /// <summary>A cap chosen: dollars, or <c>none</c> (no total, each call still its own budget).</summary>
    public sealed record Cap(double? TotalUsd, string Text);

    /// <summary>The cap chosen now: <paramref name="maxCost"/>, else <c>release.maxCost</c>; null when neither is set.</summary>
    public static Cap? Choose(StangentConfig config, string? maxCost)
    {
        var (value, from) = maxCost is not null ? (maxCost, "--max-cost") : (config.Release.MaxCost, "release.maxCost");
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();
        if (value == "none") return new Cap(null, "none");
        // A call's own budget can't go below a cent, so a smaller cap couldn't be kept (as D557's fresh check).
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d >= 0.01)
            return new Cap(d, d.ToString(CultureInfo.InvariantCulture));
        throw new StangentException("usage", $"{from} is a dollar amount of at least 0.01, or none (no total): not '{value}'.", ExitCodes.Usage);
    }

    /// <summary>The release's cap: <c>--max-cost</c> given now (it replaces the ledger's), else the one on the ledger, else
    /// <c>release.maxCost</c> (then kept on the ledger). A cap chosen for a release is never loosened by stangent.yaml
    /// (fresh check: the config's $10 overwrote a run's $1 at its first check).</summary>
    internal static Cap? Resolve(StangentRepo repo, string dir, string? maxCost)
    {
        var path = Path.Combine(dir, LedgerFile);
        if (maxCost is null && Kept(dir) is { } kept) return kept;
        var chosen = Choose(repo.Config, maxCost);
        if (chosen is null) return null;
        Directory.CreateDirectory(dir);
        Quotes.WriteAtomic(path, CanonicalJson.Serialize(new JsonObject { ["capUsd"] = chosen.TotalUsd, ["cap"] = chosen.Text }));
        return chosen;
    }

    /// <summary>The cap on the release's ledger, read only.</summary>
    static Cap? Kept(string dir) =>
        PageRun.LoadJson(Path.Combine(dir, LedgerFile)) is JsonObject l && (string?)l["cap"] is { } text ? new Cap((double?)l["capUsd"], text) : null;

    /// <summary>Every call of the release, checked or not.</summary>
    public static double Spent(string dir)
    {
        var steps = Path.Combine(dir, "steps");
        return !Directory.Exists(steps) ? 0 : Directory.GetDirectories(steps)
            .Select(d => PageRun.LoadJson(Path.Combine(d, StepFile)) is JsonObject s ? Usage.FromJson(s["usage"]).CostUsd : 0).Sum();
    }

    static double Left(string dir, Cap cap) => cap.TotalUsd is { } t ? t - Spent(dir) : double.MaxValue;

    static JsonObject Ai(string dir, Cap? cap, string? why = null)
    {
        var o = new JsonObject { ["ran"] = cap is not null, ["cap"] = cap?.Text, ["spentUsd"] = Math.Round(Spent(dir), 6) };
        if (cap?.TotalUsd is { } t) o["leftUsd"] = Math.Round(Math.Max(0, t - Spent(dir)), 6);
        if (why is not null) o["why"] = why;
        return o;
    }

    static JsonObject NotRun(string dir, string why) => new() { ["ai"] = Ai(dir, null, why), ["summary"] = $"No AI ran: {why}." };

    // ---- steps: prepared, handed out, checked ------------------------------------------------------------------------

    /// <summary>A step prepared: its input written, its record started, and it made the release's current step.</summary>
    static JsonObject Begin(StangentRepo repo, string id, string name, string kind, string agent, string schema, double callUsd, string input, JsonObject meta)
    {
        var dir = Dir(repo.Root, id);
        var sdir = StepDir(dir, name);
        Stangent.Core.RunShelf.Clear(sdir);   // AU.2: an earlier run is kept under .stangent/runs/
        Directory.CreateDirectory(sdir);
        File.WriteAllText(Path.Combine(sdir, InputFile), input);
        var step = new JsonObject
        {
            ["name"] = name, ["kind"] = kind, ["agent"] = agent, ["schema"] = schema, ["callUsd"] = callUsd,
            ["usage"] = Usage.None.ToJson(), ["retryUsed"] = false, ["result"] = "prepared", ["meta"] = meta,
        };
        Quotes.WriteAtomic(Path.Combine(sdir, StepFile), CanonicalJson.Serialize(step));
        Directory.CreateDirectory(Root(repo.Root));
        Quotes.WriteAtomic(Path.Combine(Root(repo.Root), CurrentFile), CanonicalJson.Serialize(new JsonObject { ["id"] = id, ["step"] = name }));
        return step;
    }

    static JsonObject? LoadStep(string dir, string name) => PageRun.LoadJson(Path.Combine(StepDir(dir, name), StepFile)) as JsonObject;
    static void SaveStep(string dir, JsonObject step) => Quotes.WriteAtomic(Path.Combine(StepDir(dir, (string)step["name"]!), StepFile), CanonicalJson.Serialize(step));
    static bool Final(JsonObject? step) => (string?)step?["result"] is "checked" or "failed";

    /// <summary>The driver's next call for <paramref name="step"/>: its agent, prompt, schema, the command that checks it, and its
    /// limits. A read-only step reads a throwaway worktree of <c>commit</c> the driver makes; the rewrite edits its scratch copy.</summary>
    static JsonObject Next(StangentRepo repo, string dir, Cap cap, JsonObject step, bool retry)
    {
        var root = repo.Root;
        var sdir = StepDir(dir, (string)step["name"]!);
        var prompt = $"Input: {Rel(root, Path.Combine(sdir, InputFile))}\nWrite your JSON to: {Rel(root, Path.Combine(sdir, OutputFile))}";
        if (retry) prompt += $"\nYour previous attempt: {Rel(root, Path.Combine(sdir, "previous-" + OutputFile))}\nWhat to fix: {Rel(root, Path.Combine(sdir, "feedback.md"))}";
        var budget = Usage.Budget(Math.Min((double)step["callUsd"]!, Left(dir, cap)));
        var meta = step["meta"]!.AsObject();
        JsonObject limits;
        if ((string)step["kind"]! == "rewrite")
        {
            var scratch = (string)meta["scratch"]!;
            var rule = ClaudeRules.Absolute(scratch);
            limits = new JsonObject
            {
                ["cwd"] = scratch,
                ["tools"] = "Read,Grep,Glob,Edit,Write",
                ["allowedTools"] = new JsonArray($"Read({rule}/**)", $"Edit({rule}/**)"),
                ["disallowedTools"] = new JsonArray($"Read({rule}/.stangent/**)", $"Edit({rule}/.stangent/**)", $"Edit({rule}/.git)", $"Edit({rule}/.git/**)",
                    $"Edit({rule}/{StangentRepo.ConfigFile})"),
                ["permissionMode"] = "dontAsk", ["maxTurns"] = RewriteTurns, ["maxBudgetUsd"] = budget,
            };
        }
        else
        {
            var rule = ClaudeRules.Absolute(root);
            limits = new JsonObject
            {
                ["root"] = rule,
                ["tools"] = "Read,Grep,Glob",
                ["allowedTools"] = new JsonArray($"Read({rule}/**)"),
                ["disallowedTools"] = new JsonArray($"Read({rule}/.stangent/**)", $"Read({rule}/.git/**)"),
                ["permissionMode"] = "dontAsk", ["maxTurns"] = ReadTurns, ["maxBudgetUsd"] = budget,
            };
        }
        var next = new JsonObject
        {
            ["action"] = "run", ["retry"] = retry, ["agent"] = (string)step["agent"]!, ["schema"] = (string)step["schema"]!,
            ["check"] = "ai-check", ["step"] = (string)step["name"]!, ["prompt"] = prompt,
            ["input"] = Rel(root, Path.Combine(sdir, InputFile)), ["output"] = Rel(root, Path.Combine(sdir, OutputFile)),
            ["limits"] = limits,
        };
        if ((string?)meta["commit"] is { } commit) next["commit"] = commit;
        return next;
    }

    static JsonObject Handed(StangentRepo repo, string dir, Cap cap, JsonObject step, string summary) => new()
    {
        ["ai"] = Ai(dir, cap), ["summary"] = summary, ["next"] = Next(repo, dir, cap, step, (string?)step["result"] == "retry"),
    };

    /// <summary>
    /// <c>release ai-check</c>: the current step's answer checked by code. The call's cost goes on the ledger first. A broken
    /// answer, a recommendation or word that fails the check, or a rewrite that fails one of its four checks gets one retry
    /// while money is left; then what passed is kept and the rest is dropped and said. <paramref name="recordOnly"/>: a call the
    /// driver stopped after (cap, limit, error), its cost counted and nothing checked.
    /// </summary>
    public static JsonObject Check(StangentRepo repo, Usage? usage, ReleaseBuild.Hooks h, bool recordOnly = false)
    {
        var root = repo.Root;
        var current = PageRun.LoadJson(Path.Combine(Root(root), CurrentFile)) as JsonObject
            ?? throw new StangentException("not_prepared", "No release AI step is under way: run `stangent release advise | explain | rewrite` first.", ExitCodes.Usage);
        var id = (string)current["id"]!;
        var dir = Dir(root, id);
        var step = LoadStep(dir, (string)current["step"]!)
            ?? throw new StangentException("not_prepared", $"The release AI step {current["step"]} isn't there any more: prepare it again.", ExitCodes.Usage);
        step["usage"] = Usage.FromJson(step["usage"]).Add(usage ?? Usage.None).ToJson();
        SaveStep(dir, step);
        var cap = Kept(dir) ?? new Cap(null, "none");
        if (recordOnly) return new JsonObject { ["run"] = "recorded", ["ai"] = Ai(dir, cap), ["summary"] = $"The call's cost is on the release's ledger; {step["name"]} wasn't checked." };
        if (Final(step))
            return new JsonObject { ["run"] = (string)step["result"]!, ["ai"] = Ai(dir, cap), ["summary"] = $"{step["name"]} was already checked; this call's cost is counted." };

        var sdir = StepDir(dir, (string)step["name"]!);
        var outPath = Path.Combine(sdir, OutputFile);
        var errors = new List<string>();
        var output = PageChecks.Parse(File.Exists(outPath) ? File.ReadAllText(outPath) : "", errors) as JsonObject;
        if (errors.Count == 0 && output is null) errors.Add("The output isn't a JSON object.");
        if (errors.Count == 0) errors.AddRange(SchemaRegistry.Embedded.ValidateDeep((string)step["schema"]!, output!.ToJsonString()).Select(e => $"Schema: {e}"));
        if (output is null && (!File.Exists(outPath) || new FileInfo(outPath).Length == 0))
            errors.Insert(0, "You returned no answer (most likely you ran out of turns or budget). This time, answer sooner.");

        var kind = (string)step["kind"]!;
        var outcome = errors.Count > 0 ? new Outcome(new JsonObject(), [], [], "no usable answer")
            : kind switch
            {
                "advise" => Advised(sdir, step, output!),
                "explain" => Explained(sdir, output!),
                "rewrite" => ReleaseRewrite.Checked(repo, step, output!, h),
                _ => throw new StangentException("invalid_step", $"Unknown release AI step kind {kind}.", ExitCodes.Failed),
            };
        var problems = errors.Concat(outcome.Problems).ToList();
        if (problems.Count > 0 && (bool?)step["retryUsed"] != true && Left(dir, cap) >= 0.01)
        {
            step["retryUsed"] = true;
            step["result"] = "retry";
            SaveStep(dir, step);
            var sb = new StringBuilder("# The code check failed\n\nWrite the whole answer again, fixing every problem below. After one more check, what still fails is dropped");
            sb.Append(kind == "rewrite" ? " and the rewrite isn't offered.\n\n" : ".\n\n");
            foreach (var p in problems.Take(40)) sb.Append($"- {p}\n");
            File.WriteAllText(Path.Combine(sdir, "feedback.md"), sb.ToString());
            if (File.Exists(outPath)) File.Move(outPath, Path.Combine(sdir, "previous-" + OutputFile), overwrite: true);
            else File.WriteAllText(Path.Combine(sdir, "previous-" + OutputFile), "(no output)");
            return new JsonObject
            {
                ["run"] = "retry", ["step"] = (string)step["name"]!, ["ai"] = Ai(dir, cap),
                ["problems"] = new JsonArray([.. problems.Select(p => (JsonNode)p)]),
                ["summary"] = $"{problems.Count} problem(s); one retry.",
                ["next"] = Next(repo, dir, cap, step, retry: true),
            };
        }

        var result = outcome.Result;
        step["result"] = errors.Count > 0 ? "failed" : "checked";
        result["dropped"] = new JsonArray([.. outcome.Dropped.Select(d => (JsonNode)d)]);
        Quotes.WriteAtomic(Path.Combine(sdir, ResultFile), CanonicalJson.Serialize(result));
        SaveStep(dir, step);
        var reply = new JsonObject { ["run"] = "checked", ["step"] = (string)step["name"]!, ["ai"] = Ai(dir, cap), ["summary"] = errors.Count > 0 ? "No usable answer." : outcome.Summary };
        foreach (var (k, v) in result) reply[k] = v?.DeepClone();
        switch (kind)
        {
            case "advise" when (string?)step["meta"]!["branch"] is { } branch:
                AdviceToBuild(repo, branch, step, result);
                break;
            case "explain":
                var state = ReleaseBuild.Load(root, (string)step["meta"]!["branch"]!);
                var next = ExplainNext(repo, state, id, cap, out var note);
                if (next is not null) { reply["next"] = next; reply["summary"] = $"{reply["summary"]} Next: {next["step"]}."; }
                else reply["summary"] = $"{reply["summary"]} {note}";
                break;
            case "rewrite":
                ReleaseRewrite.ToBuild(repo, step, result, Usage.FromJson(step["usage"]).CostUsd);
                break;
        }
        reply["ai"] = Ai(dir, cap);
        return reply;
    }

    internal sealed record Outcome(JsonObject Result, List<string> Problems, List<string> Dropped, string Summary);

    // ---- advice at a choice (D629, D614 (4)) ---------------------------------------------------------------------------

    sealed record Item(string Id, string Title, string What, List<(string Choice, string Text)> Choices);

    /// <summary>
    /// D629 at a plan's dependency findings: one call for all of them. Each finding's choices are D627's three, and with a cap
    /// the rewrite (D628) for an "added" one. The commits involved are the finding's ticket's and the left-out ones it needs.
    /// </summary>
    public static JsonObject AdvisePlan(StangentRepo repo, JsonObject plan, string? maxCost)
    {
        var root = repo.Root;
        var id = IdOf(plan);
        var dir = Dir(root, id);
        var findings = plan["dependencies"]?["findings"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        var cap = Resolve(repo, dir, maxCost);
        if (cap is null) return NotRun(dir, NoCap);
        if (findings.Count == 0) return new JsonObject { ["ai"] = Ai(dir, cap), ["recommendations"] = new JsonArray(), ["summary"] = "No dependency finding: nothing to advise on." };
        AiPolicy.EnsureAllowed(repo.Config, "release advise");
        var name = PlanStep(plan);
        var have = LoadStep(dir, name);
        if (Final(have))
            return new JsonObject { ["ai"] = Ai(dir, cap), ["recommendations"] = PlanAdvice(repo, plan), ["summary"] = "Already advised: the kept recommendations." };
        if (Left(dir, cap) < 0.01) return new JsonObject { ["ai"] = Ai(dir, cap, "the cap ran out"), ["summary"] = "No advice: the release's cap is spent." };
        if (have is not null) return Handed(repo, dir, cap, have, "Advice on the plan's findings, under way.");

        var source = (string)plan["source"]!["commit"]!;
        var items = new List<Item>();
        var commits = new List<string>();
        for (var i = 0; i < findings.Count; i++)
        {
            var f = findings[i];
            var ticket = (string)f["ticket"]!;
            var choices = f["choices"]!.AsArray().OfType<JsonObject>().Select(c => ((string)c["choice"]!, (string)c["text"]!)).ToList();
            if ((string)f["kind"]! == "added")
                choices.Add(("rewrite", $"Release {ticket} without {f["needs"]}, its change rewritten onto `{plan["target"]!["ref"]}`'s code by AI on a scratch copy, checked by code, then accepted or rejected by the person"));
            items.Add(new Item($"finding-{i + 1}", $"{ticket} needs {f["needs"]} ({f["kind"]}, {f["mark"]})", (string?)f["what"] ?? "", choices));
            commits.AddRange(plan["picked"]!.AsArray().OfType<JsonObject>().Where(p => p["tickets"]!.AsArray().Any(t => (string)t! == ticket)).Select(p => (string)p["commit"]!));
            commits.AddRange(f["needsCommits"]?.AsArray().OfType<JsonObject>().Select(c => (string)c["commit"]!) ?? []);
        }
        var meta = new JsonObject
        {
            ["commit"] = source, ["branch"] = null, ["findings"] = FindingsKey(plan),
            ["items"] = ItemsJson(items),
            ["tickets"] = new JsonArray([.. findings.Select(f => (JsonNode)(string)f["ticket"]!)]),
        };
        var step = BeginAdvice(repo, id, name, root, items, commits.Distinct(O).ToList(), meta);
        return Handed(repo, dir, cap, step, $"Advice on {findings.Count} finding(s): the adviser reads the commits involved.");
    }

    /// <summary>D629 and D614 (4) at the conflict a build stopped on: what each side does and a recommendation among the
    /// conflict's choices. The commits involved: the one being picked and those the clashes name.</summary>
    public static JsonObject AdviseConflict(StangentRepo repo, string? branch, string? maxCost)
    {
        var root = repo.Root;
        var state = ReleaseBuild.Load(root, branch);
        var id = IdOfState(state);
        var dir = Dir(root, id);
        var cap = Resolve(repo, dir, maxCost);
        if (cap is null) return NotRun(dir, NoCap);
        if (state["stopped"] is not JsonObject stopped || (string?)stopped["kind"] == "rewrite")
            throw new StangentException("not_stopped", $"{state["branch"]} isn't stopped on a conflict: nothing to advise on.", ExitCodes.Usage);
        AiPolicy.EnsureAllowed(repo.Config, "release advise");
        var name = $"advise-conflict-{stopped["stop"]}-{stopped["short"]}";
        var have = LoadStep(dir, name);
        if (Final(have)) return new JsonObject { ["ai"] = Ai(dir, cap), ["advice"] = stopped["advice"]?.DeepClone(), ["summary"] = "Already advised on this conflict." };
        if (Left(dir, cap) < 0.01) return new JsonObject { ["ai"] = Ai(dir, cap, "the cap ran out"), ["summary"] = "No advice: the release's cap is spent." };
        if (have is not null) return Handed(repo, dir, cap, have, "Advice on the conflict, under way.");

        var target = (string)state["target"]!["ref"]!;
        var choices = stopped["choices"]!.AsArray().OfType<JsonObject>().Select(c => ((string)c["choice"]!, (string)c["what"]!))
            .GroupBy(c => c.Item1).Select(g => (g.Key, string.Join("; ", g.Select(x => x.Item2)))).ToList();
        var item = new Item("conflict", $"`{stopped["short"]}` \"{stopped["subject"]}\" clashed with {ReleaseConflict.WithWords((string)stopped["with"]!, target)}",
            ReleaseConflict.Markdown(stopped, state, choices: false), choices);
        var commits = new List<string> { (string)stopped["from"]! };
        foreach (var x in stopped["files"]!.AsArray().OfType<JsonObject>().SelectMany(f => f["clashes"]!.AsArray().OfType<JsonObject>()))
            foreach (var k in new[] { "last", "leftOut" })
                if ((string?)x[k]?["commit"] is { } c) commits.Add(c);
        var meta = new JsonObject
        {
            ["commit"] = ReleaseBuild.Head(ReleaseBuild.Top(root, state)), ["branch"] = (string)state["branch"]!,
            ["pick"] = (int)stopped["pick"]!, ["stop"] = (int?)stopped["stop"], ["from"] = (string)stopped["from"]!, ["items"] = ItemsJson([item]),
        };
        var step = BeginAdvice(repo, id, name, ReleaseBuild.Top(root, state), [item], commits.Distinct(O).ToList(), meta);
        return Handed(repo, dir, cap, step, "Advice on the conflict: what each side does, and a recommendation.");
    }

    static JsonArray ItemsJson(List<Item> items) => new([.. items.Select(i => (JsonNode)new JsonObject
    {
        ["id"] = i.Id, ["choices"] = new JsonArray([.. i.Choices.Select(c => (JsonNode)new JsonObject { ["choice"] = c.Choice, ["text"] = c.Text })]),
    })]);

    static JsonObject BeginAdvice(StangentRepo repo, string id, string name, string gitDir, List<Item> items, List<string> commits, JsonObject meta)
    {
        var sb = new StringBuilder("# Instructions\n\n").Append(AiStep.Instructions("release-adviser.md"));
        sb.Append("\n# The items\n\n");
        foreach (var i in items)
        {
            sb.Append($"## {i.Id}: {i.Title}\n\n");
            if (i.What.Length > 0) sb.Append(i.What.TrimEnd()).Append("\n\n");
            sb.Append("Choices offered (recommend one, by its id):\n\n");
            foreach (var (choice, text) in i.Choices) sb.Append($"- `{choice}`: {text}\n");
            sb.Append('\n');
        }
        var diff = new StringBuilder();
        sb.Append("# The commits involved\n\nEach file's lines: `+` added, numbered on the new side; `-` removed, numbered on the old side; ` ` unchanged.\n\n");
        foreach (var c in commits)
        {
            var text = CommitDiff(gitDir, c);
            diff.Append(text);
            var subject = ReleaseGit.Run(gitDir, ["log", "-1", "--format=%s", c])?.Trim() ?? "";
            // G.2 (D688): a commit's message is a person's text, fenced as data like its diff.
            sb.Append($"## Commit `{ReleaseBuild.Short(c)}`\n\n").Append(Untrusted.Wrap($"commit {ReleaseBuild.Short(c)}'s message", subject)).Append('\n');
            PrExplain.Files(sb, PrExplain.Parse(text));
        }
        sb.Append("# Output schema\n\n```json\n").Append(SchemaRegistry.EmbeddedText(AdviserSchema).TrimEnd('\n')).Append("\n```\n");
        var step = Begin(repo, id, name, "advise", Adviser, AdviserSchema, AdviceUsd, sb.ToString(), meta);
        File.WriteAllText(Path.Combine(StepDir(Dir(repo.Root, id), name), PrExplain.ChangeFile), diff.ToString());
        return step;
    }

    /// <summary>One commit's change as a diff from the repo's root, renames followed.</summary>
    internal static string CommitDiff(string gitDir, string commit) =>
        ReleaseGit.Run(gitDir, ["show", "--format=", "--no-color", "--no-ext-diff", "-M", "--relative", commit]) ?? "";

    /// <summary>The adviser's answer: each recommendation names an item given and one of its offered choices, once, and cites a
    /// line the commits involved add or remove; a side of a conflict cites one too. Else it is dropped and said.</summary>
    static Outcome Advised(string sdir, JsonObject step, JsonObject output)
    {
        var problems = new List<string>();
        var dropped = new List<string>();
        var changed = PrExplain.Changed(PrExplain.Parse(File.ReadAllText(Path.Combine(sdir, PrExplain.ChangeFile))));
        var items = step["meta"]!["items"]!.AsArray().OfType<JsonObject>()
            .ToDictionary(i => (string)i["id"]!, i => i["choices"]!.AsArray().Select(c => (string)c!["choice"]!).Distinct(O).ToList(), O);
        var kept = new JsonArray();
        var seen = new HashSet<string>(O);
        foreach (var r in output["recommendations"]!.AsArray().OfType<JsonObject>())
        {
            var item = (string)r["item"]!;
            var choice = (string)r["choice"]!;
            if (!items.TryGetValue(item, out var offered))
            {
                problems.Add($"{item} isn't an item given ({string.Join(", ", items.Keys)})");
                dropped.Add($"{item}: not an item given");
                continue;
            }
            if (!seen.Add(item))
            {
                problems.Add($"{item} has more than one recommendation: give one");
                dropped.Add($"{item}: a second recommendation");
                continue;
            }
            if (!offered.Contains(choice))
            {
                problems.Add($"{item}: `{choice}` isn't one of the choices offered ({string.Join(", ", offered)})");
                dropped.Add($"{item}: `{choice}` wasn't offered");
                continue;
            }
            var (cites, bad) = PrExplain.Cites(r["cites"]!.AsArray(), changed);
            if (cites.Count == 0)
            {
                problems.Add($"{item} cites no line the commits involved add or remove: {string.Join(", ", bad)}");
                dropped.Add($"{item}: cites no line the commits involved add or remove");
                continue;
            }
            kept.Add(new JsonObject { ["item"] = item, ["choice"] = choice, ["why"] = PrExplain.Flat((string)r["why"]!), ["cites"] = cites });
        }
        JsonObject? sides = null;
        if (items.ContainsKey("conflict") && output["sides"] is JsonObject given)
        {
            sides = new JsonObject();
            foreach (var side in new[] { "branch", "commit" })
            {
                if (given[side] is not JsonObject s) continue;
                var (cites, bad) = PrExplain.Cites(s["cites"]!.AsArray(), changed);
                if (cites.Count == 0)
                {
                    problems.Add($"the {side} side cites no line the commits involved add or remove: {string.Join(", ", bad)}");
                    dropped.Add($"what the {side} side does: cites no changed line");
                    continue;
                }
                sides[side] = new JsonObject { ["text"] = PrExplain.Flat((string)s["text"]!), ["cites"] = cites };
            }
            if (sides.Count == 0) sides = null;
        }
        else if (items.ContainsKey("conflict")) problems.Add("say what each side does in `sides` (branch and commit)");
        var summary = $"{kept.Count} recommendation(s) kept, {dropped.Count} dropped by the code check" + (sides is null ? "" : $"; what {sides.Count} side(s) do");
        return new Outcome(new JsonObject { ["recommendations"] = kept, ["sides"] = sides }, problems, dropped, summary);
    }

    /// <summary>The conflict's kept advice, into the build's stopped conflict (the same one: its pick and commit).</summary>
    static void AdviceToBuild(StangentRepo repo, string branch, JsonObject step, JsonObject result)
    {
        var state = ReleaseBuild.Load(repo.Root, branch);
        if (state["stopped"] is not JsonObject stopped || (int?)stopped["stop"] != (int?)step["meta"]!["stop"] || (string?)stopped["from"] != (string?)step["meta"]!["from"]) return;
        var rec = result["recommendations"]!.AsArray().OfType<JsonObject>().FirstOrDefault();
        stopped["advice"] = new JsonObject
        {
            ["recommendation"] = rec is null ? null : new JsonObject { ["choice"] = rec["choice"]!.DeepClone(), ["why"] = rec["why"]!.DeepClone(), ["cites"] = rec["cites"]!.DeepClone() },
            ["sides"] = result["sides"]?.DeepClone(),
            ["dropped"] = result["dropped"]!.DeepClone(),
        };
        ReleaseBuild.Save(repo.Root, state);
    }

    static string FindingsKey(JsonObject plan) => CanonicalJson.Hash(plan["dependencies"]?["findings"]?.ToJsonString() ?? "[]")[..12];
    static string PlanStep(JsonObject plan) => $"advise-plan-{FindingsKey(plan)}";

    /// <summary>The plan's kept recommendations (each with its <c>item</c>, <c>finding-N</c>), for the build to keep beside the
    /// person's choices; empty when none was kept or none was asked for.</summary>
    public static JsonArray PlanAdvice(StangentRepo repo, JsonObject plan)
    {
        var sdir = StepDir(Dir(repo.Root, IdOf(plan)), PlanStep(plan));
        return PageRun.LoadJson(Path.Combine(sdir, ResultFile)) is JsonObject r && r["recommendations"] is JsonArray recs
            ? (JsonArray)recs.DeepClone() : [];
    }

    // ---- the words: each ticket before → after (D561's step) ----------------------------------------------------------

    /// <summary>D561's explainer on each ticket of a built release, one call per ticket, under the release's cap; the record and
    /// the release check take the kept words once every ticket is done (or the cap runs out).</summary>
    public static JsonObject Explain(StangentRepo repo, string? branch, string? maxCost)
    {
        var root = repo.Root;
        var state = ReleaseBuild.Load(root, branch);
        var id = IdOfState(state);
        var dir = Dir(root, id);
        var cap = Resolve(repo, dir, maxCost);
        if (cap is null) return NotRun(dir, NoCap);
        if ((string)state["state"]! != "built")
            throw new StangentException("not_built", $"{state["branch"]} isn't built yet ({state["state"]}): the words come once every commit is in.", ExitCodes.Usage);
        AiPolicy.EnsureAllowed(repo.Config, "release explain");
        var next = ExplainNext(repo, state, id, cap, out var note);
        return next is null
            ? new JsonObject { ["ai"] = Ai(dir, cap, note.StartsWith("The cap", StringComparison.Ordinal) ? "the cap ran out" : null), ["summary"] = note }
            : new JsonObject { ["ai"] = Ai(dir, cap), ["summary"] = $"The words for {next["ticket"]}: the explainer reads its commits.", ["next"] = next };
    }

    static string ExplainStep(JsonObject state, string key) => $"explain-{key}-{ReleaseBuild.Short((string)state["head"]!)}";

    /// <summary>The tickets in the release with a commit on the branch, in the record's order.</summary>
    static List<string> Explainable(JsonObject state) =>
        [.. state["tickets"]!.AsArray().OfType<JsonObject>().Where(t => (bool)t["in"]!).Select(t => (string)t["key"]!)
            .Where(k => state["picks"]!.AsArray().OfType<JsonObject>().Any(p => (string)p["status"]! == ReleaseBuild.Applied && ReleaseBuild.Tickets(p).Contains(k)))];

    /// <summary>The next ticket's step (an unfinished one first), or null once each is done or the cap is spent; then the record
    /// is written again with the words kept.</summary>
    static JsonObject? ExplainNext(StangentRepo repo, JsonObject state, string id, Cap cap, out string note)
    {
        var root = repo.Root;
        var dir = Dir(root, id);
        foreach (var key in Explainable(state))
        {
            var name = ExplainStep(state, key);
            var have = LoadStep(dir, name);
            if (Final(have)) continue;
            if (Left(dir, cap) < 0.01) break;
            if (have is not null) { var n = Next(repo, dir, cap, have, (string?)have["result"] == "retry"); n["ticket"] = key; note = ""; return n; }
            var next = Next(repo, dir, cap, BeginExplain(repo, state, id, name, key), retry: false);
            next["ticket"] = key;
            note = "";
            return next;
        }
        var left = Explainable(state).Count(k => !Final(LoadStep(dir, ExplainStep(state, k))));
        ReleaseRecord.Refresh(repo, state);
        note = left == 0 ? "Every ticket's words are in the release check." : $"The cap ran out: {left} ticket(s) not explained, said in the release check.";
        return null;
    }

    static JsonObject BeginExplain(StangentRepo repo, JsonObject state, string id, string name, string key)
    {
        var top = ReleaseBuild.Top(repo.Root, state);
        var git = Path.Combine(top, (string)state["prefix"]!);
        var commits = state["picks"]!.AsArray().OfType<JsonObject>()
            .Where(p => (string)p["status"]! == ReleaseBuild.Applied && ReleaseBuild.Tickets(p).Contains(key)).Select(p => (string)p["commit"]!).ToList();
        var diff = string.Concat(commits.Select(c => CommitDiff(git, c)));
        var title = state["tickets"]!.AsArray().OfType<JsonObject>().First(t => (string)t["key"]! == key)["title"];
        var sb = new StringBuilder("# Instructions\n\n").Append(AiStep.Instructions("change-explainer.md"));
        sb.Append($"\n# This change\n\nNot a pull request: ticket **{key}** as it goes out in release `{state["branch"]}` into `{state["target"]!["ref"]}`, ");
        sb.Append($"its {commits.Count} commit(s) on the release branch ({string.Join(", ", commits.Select(c => $"`{ReleaseBuild.Short(c)}`"))}). Read \"the PR\" above as this ticket's change.\n");
        // G.2 (D688): the ticket's title is a person's text, fenced as data.
        if (title is not null) sb.Append("\nThe ticket's title:\n\n").Append(Untrusted.Wrap($"ticket {key}, title", (string)title!));
        sb.Append("\n# Where the change runs (from the code map)\n\nNot given for a release's ticket: read the code around the change in the repo.\n");
        sb.Append("\n# The PM's rules this change touches\n\nNo ruling of the PM's is given here: leave `rules` empty.\n");
        var input = PrExplain.Change(sb, PrExplain.Parse(diff), PrExplain.OutputSchema);
        var meta = new JsonObject { ["commit"] = (string)state["head"]!, ["branch"] = (string)state["branch"]!, ["ticket"] = key };
        var step = Begin(repo, id, name, "explain", PrExplain.Agent, PrExplain.OutputSchema, WordsUsd, input, meta);
        var sdir = StepDir(Dir(repo.Root, id), name);
        File.WriteAllText(Path.Combine(sdir, PrExplain.ChangeFile), diff);
        Quotes.WriteAtomic(Path.Combine(sdir, PrExplain.ContextFile), CanonicalJson.Serialize(new JsonObject
        {
            ["runs"] = new JsonArray(), ["callers"] = new JsonArray(), ["rules"] = new JsonArray(), ["disputed"] = new JsonArray(),
        }));
        return step;
    }

    /// <summary>D561's code check, the same as a PR's: every change and risk cites a line the ticket adds or removes.</summary>
    static Outcome Explained(string sdir, JsonObject output)
    {
        var items = PrExplain.Explained(sdir, sdir, output);
        return new Outcome(items.Result, items.Problems, items.Dropped, items.Kept);
    }

    // ---- the rewrite (D628) ----------------------------------------------------------------------------------------

    /// <summary>D628: <c>stangent-release-adapter</c> on a scratch copy where the build stopped (a conflict, or before a ticket
    /// <c>release build --rewrite</c> named). Only under a cap: without one it isn't offered (D628 (5)).</summary>
    public static JsonObject Rewrite(StangentRepo repo, string? branch, string? maxCost)
    {
        var root = repo.Root;
        var state = ReleaseBuild.Load(root, branch);
        var id = IdOfState(state);
        var dir = Dir(root, id);
        var cap = Resolve(repo, dir, maxCost)
            ?? throw new StangentException("no_cap", $"The rewrite is an AI step and runs only under a cost cap (D628 (5)): {NoCapHint}.", ExitCodes.Usage);
        if (state["stopped"] is not JsonObject stopped)
            throw new StangentException("not_stopped", $"{state["branch"]} isn't stopped: a rewrite is offered at a conflict or before a ticket `release build --rewrite` named.", ExitCodes.Usage);
        var (key, _) = ReleaseRewrite.Scope(state);
        var name = $"rewrite-{key}-{stopped["stop"]}-{ReleaseBuild.Short((string)stopped["from"]!)}";
        var have = LoadStep(dir, name);
        if (Final(have)) return new JsonObject
        {
            ["ai"] = Ai(dir, cap), ["rewrite"] = stopped["rewrite"]?.DeepClone(),
            ["summary"] = $"{key}'s rewrite was already made and checked at this stop; one that failed isn't made again (it was paid for once): pick another of the stop's choices.",
        };
        if (Left(dir, cap) < 0.01) return new JsonObject { ["ai"] = Ai(dir, cap, "the cap ran out"), ["summary"] = "No rewrite: the release's cap is spent." };
        if (have is not null) return Handed(repo, dir, cap, have, $"{key}'s rewrite, under way.");
        AiPolicy.EnsureAllowed(repo.Config, "release rewrite");
        var (input, meta) = ReleaseRewrite.Input(repo, state);
        var step = Begin(repo, id, name, "rewrite", Adapter, AdapterSchema, RewriteUsd, input, meta);
        return Handed(repo, dir, cap, step, $"{key}'s change rewritten onto `{state["target"]!["ref"]}` by the adapter on a scratch copy; code checks it after.");
    }

    // ---- what the record and the release check say (D647 (6)) ---------------------------------------------------------

    /// <summary>The record's <c>ai</c>: the cap, what the release's steps spent, the kept words of each ticket, the rewrites.</summary>
    public static JsonObject RecordSection(StangentRepo repo, JsonObject state)
    {
        var dir = Dir(repo.Root, IdOfState(state));
        var cap = Kept(dir)?.Text ?? (string?)state["ai"]?["cap"];
        var words = new JsonArray();
        if (state["head"] is not null)
            foreach (var key in Explainable(state))
                if (PageRun.LoadJson(Path.Combine(StepDir(dir, ExplainStep(state, key)), ResultFile)) is JsonObject r)
                    words.Add(new JsonObject
                    {
                        ["ticket"] = key, ["changes"] = r["changes"]?.DeepClone() ?? new JsonArray(),
                        ["risks"] = new JsonArray([.. (r["risks"] as JsonArray ?? []).OfType<JsonObject>().Select(x => (JsonNode)new JsonObject
                        {
                            ["text"] = x["text"]!.DeepClone(), ["impact"] = x["impact"]?.DeepClone(), ["who"] = x["who"]?.DeepClone(), ["cites"] = x["cites"]!.DeepClone(),
                        })]),
                    });
        var inKeys = state["tickets"]!.AsArray().OfType<JsonObject>().Where(t => (bool)t["in"]!).Select(t => (string)t["key"]!).ToHashSet(O);
        var rewritten = new JsonArray([.. (state["rewritten"] as JsonArray ?? []).OfType<JsonObject>().Where(r => inKeys.Contains((string)r["ticket"]!)).Select(r => (JsonNode)new JsonObject
        {
            ["ticket"] = r["ticket"]!.DeepClone(), ["from"] = r["from"]!.DeepClone(), ["commit"] = r["commit"]!.DeepClone(), ["summary"] = r["summary"]!.DeepClone(),
        })]);
        return new JsonObject { ["cap"] = cap, ["spentUsd"] = Math.Round(Spent(dir), 6), ["words"] = words, ["rewritten"] = rewritten };
    }

    /// <summary>The release check's AI parts: the words per ticket and the rewrites.</summary>
    internal static void WordsSections(StringBuilder sb, JsonObject state, JsonObject ai)
    {
        var target = (string)state["target"]!["ref"]!;
        var words = ai["words"]!.AsArray().OfType<JsonObject>().ToList();
        if (words.Count > 0)
        {
            sb.Append("## What each ticket changes (by AI, every sentence tied to a changed line)\n\n");
            foreach (var w in words)
            {
                sb.Append($"### {w["ticket"]}\n\n");
                var changes = w["changes"]!.AsArray().OfType<JsonObject>().ToList();
                if (changes.Count == 0) sb.Append("Nothing kept: no sentence tied to a changed line.\n");
                foreach (var c in changes) sb.Append($"- Before: {c["before"]} After: {c["after"]} ({Cites(c["cites"])})\n");
                var risks = w["risks"]!.AsArray().OfType<JsonObject>().ToList();
                if (risks.Count > 0)
                {
                    sb.Append("\nWorth checking:\n\n");
                    foreach (var r in risks) sb.Append($"- {r["text"]} ({Cites(r["cites"])})\n");
                }
                sb.Append('\n');
            }
        }
        var rewritten = ai["rewritten"]!.AsArray().OfType<JsonObject>().ToList();
        if (rewritten.Count > 0)
        {
            sb.Append("## Rewritten by AI\n\n");
            foreach (var r in rewritten)
                sb.Append($"- ⚠ **{r["ticket"]}** was rewritten by AI (stangent-release-adapter) onto `{target}`'s code as `{ReleaseBuild.Short((string)r["commit"]!)}`, " +
                    $"standing for {string.Join(", ", r["from"]!.AsArray().Select(c => $"`{ReleaseBuild.Short((string)c!)}`"))}: {r["summary"]} Code checked that it touches only " +
                    "its files, builds, and passes the full suite and its own tests; whether it is right is for the team to read before merging.\n");
            sb.Append('\n');
        }
    }

    /// <summary>What ran under which cap, or that none did, and the words still to write.</summary>
    internal static void CapLine(StringBuilder sb, JsonObject state, JsonObject ai)
    {
        var words = ai["words"]!.AsArray().OfType<JsonObject>().ToList();
        if ((string?)ai["cap"] is not { } cap) { sb.Append($"No AI ran: {NoCapHint}.\n\n"); return; }
        var spent = ((double)ai["spentUsd"]!).ToString("0.00", CultureInfo.InvariantCulture);
        sb.Append($"AI steps under a cap of {(cap == "none" ? "no total (none)" : "$" + cap)}: ${spent} spent.");
        var explainable = Explainable(state);
        if (words.Count == 0 && explainable.Count > 0)
            sb.Append($" The words for each ticket are not written yet: `plugin/scripts/release-run.sh explain --branch {state["branch"]}` writes them (paid, under the cap).");
        else if (words.Count < explainable.Count)
            sb.Append($" Not explained (the cap ran out): {string.Join(", ", explainable.Where(k => !words.Any(w => (string)w["ticket"]! == k)))}.");
        sb.Append("\n\n");
    }

    internal static string Cites(JsonNode? cites) => string.Join(", ", (cites as JsonArray ?? []).Select(c => $"`{c}`"));

    /// <summary>A kept recommendation in plain words: what it picks, why, the lines it rests on.</summary>
    internal static string Recommended(JsonNode rec, string choiceWords) => $"AI recommended: {Reasoned(rec, choiceWords)}";

    /// <summary>"add REL-6 to the release, because … (`cites`)": the pick, its reason and the lines it rests on.</summary>
    internal static string Reasoned(JsonNode rec, string choiceWords)
    {
        // "because Both commits …" (bar 5): the reason's first word lowered, unless it reads as a name (REL-6, API).
        var why = ((string)rec["why"]!).TrimEnd('.');
        if (why.Length > 1 && char.IsUpper(why[0]) && char.IsLower(why[1])) why = char.ToLowerInvariant(why[0]) + why[1..];
        return $"{choiceWords}, because {why} ({Cites(rec["cites"])})";
    }
}
