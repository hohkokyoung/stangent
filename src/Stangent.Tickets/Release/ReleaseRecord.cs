using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;

namespace Stangent.Tickets.Release;

/// <summary>
/// The release check (the MR's description) and the record (D612, contract <c>release-record</c> v1):
/// <c>specs/releases/&lt;target&gt;/&lt;date&gt;-&lt;MR&gt;.json</c> and its Markdown twin, written in the person's checkout and
/// left uncommitted (layer 3's records MR commits it, D625). Before layer 3 opens the MR, <c>&lt;MR&gt;</c> is <c>local</c>.
/// </summary>
public static partial class ReleaseRecord
{
    public const string Contract = "release-record.v1.json";
    static readonly StringComparer O = StringComparer.Ordinal;

    public static JsonObject Build(StangentRepo repo, JsonObject state, string head, JsonObject tests, string? review, DateTimeOffset now)
    {
        var root = repo.Root;
        var top = ReleaseBuild.Top(root, state);
        var baseCommit = (string)state["base"]!;
        var branch = (string)state["branch"]!;
        var target = (string)state["target"]!["ref"]!;
        var picks = state["picks"]!.AsArray().OfType<JsonObject>().Where(p => (string)p["status"]! == ReleaseBuild.Applied).ToList();
        var ticketsIn = state["tickets"]!.AsArray().OfType<JsonObject>().Where(t => (bool)t["in"]!).Select(t => (string)t["key"]!).ToHashSet(O);

        var commits = new JsonArray([.. picks.Select(p =>
        {
            var c = new JsonObject
            {
                ["commit"] = (string)p["commit"]!, ["from"] = ReleaseBuild.Origin(p), ["short"] = ReleaseBuild.Short((string)p["commit"]!),
                ["subject"] = (string)p["subject"]!, ["tickets"] = p["tickets"]!.DeepClone(), ["conflict"] = (string?)p["conflict"],
            };
            if (p["rewritten"] is JsonObject rw) c["rewritten"] = rw.DeepClone();   // D628: the AI's commit, and what it stands for
            return (JsonNode)c;
        })]);
        var tickets = new JsonArray([.. state["tickets"]!.AsArray().OfType<JsonObject>().Select(t =>
        {
            var key = (string)t["key"]!;
            return (JsonNode)new JsonObject
            {
                ["key"] = key, ["title"] = (string?)t["title"], ["in"] = (bool)t["in"]!, ["why"] = (string?)t["why"],
                ["commits"] = new JsonArray([.. picks.Where(p => ReleaseBuild.Tickets(p).Contains(key)).Select(p => (JsonNode)(string)p["commit"]!)]),
            };
        })]);
        var conflicts = new JsonArray([.. state["conflicts"]!.AsArray().OfType<JsonObject>().Select(c => (JsonNode)Advised(c, new JsonObject
        {
            ["from"] = (string)c["from"]!, ["tickets"] = c["tickets"]!.DeepClone(), ["with"] = (string)c["with"]!, ["choice"] = (string)c["choice"]!,
            ["files"] = new JsonArray([.. c["files"]!.AsArray().OfType<JsonObject>().Select(f => (JsonNode)new JsonObject
            {
                ["path"] = (string)f["path"]!,
                ["clashes"] = new JsonArray([.. f["clashes"]!.AsArray().OfType<JsonObject>().Select(x => (JsonNode)new JsonObject
                {
                    ["branch"] = x["branch"]!.DeepClone(), ["commit"] = x["commit"]!.DeepClone(), ["with"] = (string)x["with"]!,
                    ["last"] = x["last"]?.DeepClone(), ["leftOut"] = x["leftOut"]?.DeepClone(),
                })]),
            })]),
        }))]);

        var plan = state["plan"] as JsonObject;
        var migrationList = (plan?["migrations"]?["missing"] ?? state["promotes"]?["migrations"])?.AsArray().OfType<JsonObject>()
            .Where(m => plan is null || (string?)m["in"] == "released")
            .Where(m => m["tickets"]!.AsArray().Count == 0 || m["tickets"]!.AsArray().Any(t => ticketsIn.Contains((string)t!)))
            .Select(m => (JsonNode)m.DeepClone()).ToList() ?? [];
        var migrations = new JsonArray([.. migrationList]);
        var changed = ReleaseGit.RunOrFail(Path.Combine(top, (string)state["prefix"]!), "diff", "--relative", "--name-only", baseCommit, head)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
        var services = Services(repo, top, (string)state["prefix"]!, head, changed);
        var promotes = state["promotes"] is JsonObject pr ? Compare(top, state, pr) : null;

        var record = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["kind"] = (string)state["kind"]!,
            ["target"] = state["target"]!.DeepClone(),
            ["source"] = state["source"]!.DeepClone(),
            ["branch"] = new JsonObject { ["name"] = branch, ["base"] = baseCommit, ["head"] = head },
            ["mr"] = new JsonObject { ["number"] = null, ["url"] = null, ["title"] = (string)state["kind"]! == "backMerge"
                ? $"Back-merge {state["source"]!["ref"]} into {target}" : $"Release {branch} into {target}", ["description"] = "" },
            ["tickets"] = tickets,
            ["commits"] = commits,
            ["conflicts"] = conflicts,
            ["decisions"] = state["decisions"]!.DeepClone(),
            ["services"] = services,
            ["tests"] = Tests(tests),
            ["migrations"] = migrations,
            ["dates"] = new JsonObject { ["built"] = now.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), ["mrOpened"] = null, ["merged"] = null },
            ["mergedBy"] = null,
            ["deploy"] = new JsonObject { ["result"] = "unknown", ["at"] = null, ["url"] = null },
            ["promotes"] = promotes,
            ["ai"] = ReleaseAi.RecordSection(repo, state),
        };
        record["mr"]!["description"] = Check(repo, state, record, top, changed, review);
        var errors = SchemaRegistry.Embedded.ValidateDeep(Contract, record.ToJsonString());
        if (errors.Count > 0) throw new StangentException("invalid_record", $"The release record breaks {Contract} (a Stangent bug): {string.Join("; ", errors.Take(3))}", ExitCodes.Failed, errors);
        return record;
    }

    /// <summary>The suite's result as the record keeps it: the runner's printed output stays out (a rewrite's check reads it).</summary>
    static JsonObject Tests(JsonObject tests)
    {
        var copy = tests.DeepClone().AsObject();
        copy.Remove("output");
        return copy;
    }

    /// <summary>Layer 5 (D629 (3), D614 (4)): a conflict's kept advice beside the person's choice.</summary>
    static JsonObject Advised(JsonObject settled, JsonObject conflict)
    {
        if (settled["advice"] is not JsonObject advice) return conflict;
        conflict["recommendation"] = advice["recommendation"]?.DeepClone();
        conflict["sides"] = advice["sides"]?.DeepClone();
        return conflict;
    }

    /// <summary>
    /// The record written again from the build's state (layer 5's words came in, D647 (4)): the same suite result, review and
    /// built date; only while its uncommitted local copy is in the checkout (before <c>release open</c> takes the MR's number).
    /// </summary>
    public static void Refresh(StangentRepo repo, JsonObject state)
    {
        if ((string?)state["record"] is not { } rel || state["tests"] is not JsonObject tests || state["head"] is null) return;
        var path = Path.Combine(repo.Root, rel);
        if (Read(path) is not { } old) return;
        // Once the MR is open (or merged, or deployed) the record is the records MR's: never written over from here (fresh check).
        if (old["mr"]?["number"] is not null || old["dates"]?["mrOpened"] is not null || (string?)old["deploy"]?["result"] is not (null or "unknown")) return;
        var built = DateTimeOffset.Parse((string)old["dates"]!["built"]!, CultureInfo.InvariantCulture);
        var record = Build(repo, state, (string)state["head"]!, tests, (string?)state["reviewText"], built);
        Write(repo, record, (string)state["date"]!);
    }

    /// <summary>D617 (3): each tested commit against its copy here. Same by patch id, or by the lines it adds (the same change
    /// on other surroundings: prod lacks a uat hotfix next to it); else each file whose added lines differ, both sides shown.
    /// A tested commit not copied is named too.</summary>
    static JsonObject Compare(string top, JsonObject state, JsonObject promotes)
    {
        var differences = new JsonArray();
        foreach (var p in state["picks"]!.AsArray().OfType<JsonObject>())
        {
            var tested = ReleaseBuild.Origin(p);
            if ((string)p["status"]! == ReleaseBuild.Dropped)
            {
                differences.Add(new JsonObject { ["from"] = tested, ["tickets"] = p["tickets"]!.DeepClone(), ["what"] = "dropped", ["files"] = new JsonArray() });
                continue;
            }
            if ((string)p["status"]! != ReleaseBuild.Applied) continue;
            var here = (string)p["commit"]!;
            if (PatchId(top, tested) == PatchId(top, here)) continue;
            var a = Added(top, tested);
            var b = Added(top, here);
            var files = new JsonArray();
            foreach (var path in a.Keys.Union(b.Keys).Order(O))
            {
                var x = a.GetValueOrDefault(path) ?? [];
                var y = b.GetValueOrDefault(path) ?? [];
                if (x.SequenceEqual(y)) continue;
                files.Add(new JsonObject
                {
                    ["path"] = path, ["tested"] = new JsonArray([.. x.Select(l => (JsonNode)l)]), ["here"] = new JsonArray([.. y.Select(l => (JsonNode)l)]),
                });
            }
            if (files.Count > 0) differences.Add(new JsonObject { ["from"] = tested, ["tickets"] = p["tickets"]!.DeepClone(), ["what"] = "differs", ["files"] = files });
        }
        return new JsonObject
        {
            ["branch"] = (string)promotes["branch"]!, ["record"] = (string?)promotes["record"], ["sameAsTested"] = differences.Count == 0, ["differences"] = differences,
        };
    }

    static string PatchId(string top, string commit)
    {
        var diff = ReleaseGit.Run(top, ["show", "--no-color", "--no-ext-diff", "--format=", commit]) ?? "";
        return diff.Trim().Length == 0 ? "" : (ReleaseGit.Run(top, ["patch-id", "--stable"], "commit " + commit + "\n" + diff) ?? "").Split(' ')[0];
    }

    /// <summary>The lines a commit adds, by file from the repo's top.</summary>
    static Dictionary<string, List<string>> Added(string top, string commit)
    {
        var text = ReleaseGit.Run(top, ["show", "--no-renames", "--no-color", "--no-ext-diff", "-U0", "--format=", commit]) ?? "";
        var result = new Dictionary<string, List<string>>(O);
        List<string>? current = null;
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("diff --git ", StringComparison.Ordinal)) current = null;
            else if (line.StartsWith("+++ ", StringComparison.Ordinal))
            {
                var path = line == "+++ /dev/null" ? null : line[4..].StartsWith("b/", StringComparison.Ordinal) ? line[6..] : line[4..];
                current = path is null ? null : result.TryGetValue(path, out var have) ? have : result[path] = [];
            }
            else if (current is not null && line.StartsWith('+')) current.Add(line[1..]);
        }
        return result;
    }

    /// <summary>D622: the services whose folders the release changes. From <c>release.services</c>; without it, found by code
    /// (a folder with a Dockerfile, a runnable or web .NET project, a package.json with a start script), each 🟡.</summary>
    static JsonArray Services(StangentRepo repo, string top, string prefix, string head, List<string> changed)
    {
        var listed = repo.Config.Release.Services;
        List<(string Name, List<string> Folders, bool Guessed)> services;
        if (listed.Count > 0) services = [.. listed.Select(s => (s.Name, s.Folders.Select(f => f.Trim('/')).ToList(), false))];
        else
        {
            var root = Path.Combine(top, prefix);
            var files = (ReleaseGit.Run(root, ["ls-tree", "-r", "--name-only", head]) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var found = new SortedSet<string>(O);
            foreach (var f in files)
            {
                var name = f[(f.LastIndexOf('/') + 1)..];
                var dir = f.Contains('/') ? f[..f.LastIndexOf('/')] : "";
                if (name == "Dockerfile") found.Add(dir);
                else if (name.EndsWith(".csproj", StringComparison.Ordinal) && ReleaseGit.Show(root, head, f) is { } proj
                    && (proj.Contains("Microsoft.NET.Sdk.Web", StringComparison.Ordinal) || OutputExe().IsMatch(proj))) found.Add(dir);
                else if (name == "package.json" && ReleaseGit.Show(root, head, f) is { } pkg && StartScript().IsMatch(pkg)) found.Add(dir);
            }
            services = [.. found.Select(d => (d.Length == 0 ? "(the repo's root)" : d, new List<string> { d }, true))];
        }
        // Each changed file belongs to the service whose folder holds it most closely.
        var touched = new HashSet<string>(O);
        foreach (var f in changed)
        {
            var best = services.SelectMany(s => s.Folders.Select(d => (s.Name, d)))
                .Where(x => x.d.Length == 0 || f == x.d || f.StartsWith(x.d + "/", StringComparison.Ordinal))
                .OrderByDescending(x => x.d.Length).FirstOrDefault();
            if (best.Name is not null) touched.Add(best.Name);
        }
        return new JsonArray([.. services.Where(s => touched.Contains(s.Name)).Select(s => (JsonNode)new JsonObject
        {
            ["name"] = s.Name, ["guessed"] = s.Guessed, ["folders"] = new JsonArray([.. s.Folders.Select(d => (JsonNode)d)]),
        })]);
    }

    [GeneratedRegex(@"<OutputType>\s*(Win)?Exe\s*</OutputType>", RegexOptions.IgnoreCase)]
    private static partial Regex OutputExe();

    [GeneratedRegex("\"start\"\\s*:")]
    private static partial Regex StartScript();

    [GeneratedRegex(@"(?i)(^|/)(appsettings[^/]*\.json|web\.config|app\.config|[^/]*\.(ya?ml|ini|toml|properties|env)|\.env[^/]*|Dockerfile|docker-compose[^/]*)$")]
    private static partial Regex ConfigFile();

    [GeneratedRegex(@"(?i)\[(Authorize|AllowAnonymous)\b|RequireAuthorization|\bRoles\s*=|\bPolicy\s*=|\bIsInRole\b|@PreAuthorize|login_required|permission")]
    private static partial Regex AccessLine();

    /// <summary>The release check in Markdown (the MR's description): the suite's result first (D619), then the release's own
    /// parts, then Phase 6's review of the branch against its target.</summary>
    static string Check(StangentRepo repo, JsonObject state, JsonObject record, string top, List<string> changed, string? review)
    {
        var sb = new StringBuilder();
        var target = (string)state["target"]!["ref"]!;
        var branch = (string)state["branch"]!;
        var tests = record["tests"]!;
        sb.Append((string)state["kind"]! == "backMerge"
            ? $"# Back-merge `{state["source"]!["ref"]}` into `{target}` (`{branch}`)\n\nThe changes on `{state["source"]!["ref"]}` that `{target}` lacks, compared by change, brought back so the next release's base holds them (D621).\n\n"
            : $"# Release `{branch}` into `{target}`\n\n");
        sb.Append($"{((bool)tests["passed"]! ? "✅" : "❌")} **Tests:** {tests["summary"]}");
        if (tests["failed"] is JsonArray { Count: > 0 } failed) sb.Append($" Failing: {string.Join(", ", failed.Take(10).Select(f => $"`{f}`"))}{(failed.Count > 10 ? $" and {failed.Count - 10} more" : "")}.");
        sb.Append("\n\n");
        var commits = record["commits"]!.AsArray().OfType<JsonObject>().ToList();
        sb.Append($"Cut from `{state["baseRef"]}` at `{ReleaseBuild.Short((string)state["base"]!)}`; {commits.Count} commit(s) cherry-picked from `{state["source"]!["ref"]}` with `-x` (D616). " +
            "Built and tested locally by Stangent; nothing merged.\n\n");

        if (record["promotes"] is JsonObject pr)
        {
            sb.Append("## Against what was tested\n\n");
            if ((bool)pr["sameAsTested"]!) sb.Append($"Same changes as tested on `{pr["branch"]}`.\n\n");
            else
            {
                sb.Append($"⚠ Not the same as tested on `{pr["branch"]}`:\n\n");
                foreach (var d in pr["differences"]!.AsArray().OfType<JsonObject>())
                {
                    var keys = Keys(d["tickets"]);
                    if ((string)d["what"]! == "dropped") { sb.Append($"- `{ReleaseBuild.Short((string)d["from"]!)}`{keys} isn't here.\n"); continue; }
                    foreach (var f in d["files"]!.AsArray().OfType<JsonObject>())
                        sb.Append($"- `{ReleaseBuild.Short((string)d["from"]!)}`{keys}, `{f["path"]}`: tested adds {Quote(f["tested"])}, this branch adds {Quote(f["here"])}.\n");
                }
                sb.Append('\n');
            }
            if ((string?)pr["record"] is { } r) sb.Append($"Tested release: `{r}`.\n\n");
        }

        sb.Append("## Tickets\n\n");
        var rewrittenKeys = record["ai"]!["rewritten"]!.AsArray().Select(r => (string)r!["ticket"]!).ToHashSet(O);
        foreach (var t in record["tickets"]!.AsArray().OfType<JsonObject>().Where(t => (bool)t["in"]!))
            sb.Append($"- ✅ **{t["key"]}**{Title(t)}: {t["commits"]!.AsArray().Count} commit(s){(rewrittenKeys.Contains((string)t["key"]!) ? ", ⚠ rewritten by AI onto `" + target + "` (below)" : "")}\n");
        foreach (var t in record["tickets"]!.AsArray().OfType<JsonObject>().Where(t => !(bool)t["in"]!))
            sb.Append($"- ⏸ **{t["key"]}**{Title(t)} is left out: {t["why"]}\n");
        if (state["dropped"] is JsonArray { Count: > 0 } dropped)
            foreach (var d in dropped.OfType<JsonObject>().Where(d => d["dependants"]!.AsArray().Count > 0))
                sb.Append($"- {d["key"]} was dropped; after it, {string.Join(", ", d["dependants"]!.AsArray().Select(x => (string)x!))} {ReleaseBuild.Verb(d["dependants"]!.AsArray().Count)} the same files: read them.\n");
        if (commits.Any(c => c["tickets"]!.AsArray().Count == 0))
            sb.Append($"- Added by id, naming no ticket: {string.Join(", ", commits.Where(c => c["tickets"]!.AsArray().Count == 0).Select(c => $"`{c["short"]}`"))}\n");
        sb.Append('\n');
        ReleaseAi.WordsSections(sb, state, record["ai"]!.AsObject());

        var conflicts = state["conflicts"]!.AsArray().OfType<JsonObject>().ToList();
        if (conflicts.Count > 0)
        {
            sb.Append("## Conflicts, and how each was settled\n\n");
            foreach (var c in conflicts)
            {
                var places = c["files"]!.AsArray().OfType<JsonObject>().Select(f => $"`{f["path"]}`" +
                    string.Concat(f["clashes"]!.AsArray().OfType<JsonObject>().Take(3).Select(x => $" {Lines(x["branch"]!)}")));
                var choice = (string)c["choice"]! switch
                {
                    "ticket" => "the ticket's version taken", "target" => "the target's version kept",
                    "hand" => "fixed by hand", "rewrite" => "the ticket's change rewritten onto the target by AI, then accepted", _ => "the ticket dropped",
                };
                var last = c["files"]!.AsArray().OfType<JsonObject>().SelectMany(f => f["clashes"]!.AsArray().OfType<JsonObject>())
                    .Select(x => x["leftOut"] as JsonObject ?? x["last"] as JsonObject).FirstOrDefault(x => x is not null);
                sb.Append($"- `{c["short"]}`{Keys(c["tickets"])} with {ReleaseConflict.WithWords((string)c["with"]!, target)}");
                if (last is not null) sb.Append($" (`{last["short"]}`{Keys(last["tickets"])})");
                sb.Append($" in {string.Join(", ", places)}: {choice}.");
                if (c["advice"]?["recommendation"] is JsonObject rec)
                {
                    var what = (string?)c["choices"]?.AsArray().OfType<JsonObject>().FirstOrDefault(x => (string)x["choice"]! == (string)rec["choice"]!)?["what"] ?? (string)rec["choice"]!;
                    sb.Append($" {ReleaseAi.Recommended(rec, what)}.");
                }
                sb.Append('\n');
            }
            sb.Append('\n');
        }

        var decisions = record["decisions"]!.AsArray().OfType<JsonObject>().ToList();
        var plan = state["plan"] as JsonObject;
        if (decisions.Count > 0 || plan is not null)
        {
            sb.Append("## Dependencies between tickets\n\n");
            if (decisions.Count == 0) sb.Append(plan?["dependencies"]?["skipped"] is { } skipped ? $"Not checked: {skipped}.\n" : "No released ticket uses code a left-out one wrote.\n");
            foreach (var d in decisions)
            {
                var done = (string)d["choice"]! switch
                {
                    "hold" => "held back",
                    "rewrite" => (string?)d["rewrite"] switch
                    {
                        "accepted" => "released without it, its change rewritten onto the target by AI and accepted",
                        "rejected" => "held back after all: its rewrite wasn't taken",
                        _ => "to be rewritten onto the target by AI",
                    },
                    _ => "released without it",
                };
                sb.Append($"- **{d["ticket"]} needs {d["needs"]}** ({d["kind"]}): {done}, because {d["why"]}.");
                if (d["recommendation"] is JsonObject rec) sb.Append($" {ReleaseAi.Recommended(rec, ChoiceWords((string)rec["choice"]!, (string)d["ticket"]!, (string)d["needs"]!))}.");
                sb.Append('\n');
            }
            sb.Append('\n');
        }

        if (record["migrations"] is JsonArray { Count: > 0 } migrations || plan?["migrations"]?["outOfOrder"] is JsonArray { Count: > 0 })
        {
            sb.Append("## Migrations\n\n");
            foreach (var m in record["migrations"]!.AsArray().OfType<JsonObject>())
                sb.Append($"- {m["number"]}: {string.Join(", ", m["files"]!.AsArray().Select(f => $"`{f}`"))}{Keys(m["tickets"])}\n");
            foreach (var m in plan?["migrations"]?["outOfOrder"]?.AsArray().OfType<JsonObject>() ?? [])
                sb.Append($"- ⚠ {m["what"]}\n");
            sb.Append('\n');
        }

        var configs = changed.Where(f => ConfigFile().IsMatch(f)).ToList();
        var access = AccessLines(Path.Combine(top, (string)state["prefix"]!), (string)state["base"]!, (string)record["branch"]!["head"]!);
        sb.Append("## Config and access\n\n");
        if (configs.Count == 0 && access.Count == 0) sb.Append("No config file changes, and no changed line looks like an access rule.\n");
        if (configs.Count > 0) sb.Append($"Config files changed: {string.Join(", ", configs.Select(f => $"`{f}`"))}.\n");
        if (access.Count > 0)
        {
            sb.Append("🟡 Changed lines that look like access rules (found by their words, not checked):\n\n");
            foreach (var a in access.Take(20)) sb.Append($"- {a}\n");
            if (access.Count > 20) sb.Append($"- and {access.Count - 20} more\n");
        }
        sb.Append('\n');

        var targetOnly = plan?["targetOnly"]?.AsArray().OfType<JsonObject>().ToList()
            ?? TargetOnly(top, (string)state["target"]!["commit"]!, (string)state["source"]!["commit"]!);
        if (targetOnly.Count > 0)
        {
            sb.Append($"## On `{target}`, not on `{state["source"]!["ref"]}` (D621)\n\n");
            foreach (var c in targetOnly) sb.Append($"- `{c["short"]}` {c["subject"]}{Keys(c["tickets"])}\n");
            sb.Append($"\nBring them back into `{state["source"]!["ref"]}` with `stangent release back-merge --from {target} --into {state["source"]!["ref"]}`, " +
                "its own branch and MR (D621).\n\n");
        }

        var services = record["services"]!.AsArray().OfType<JsonObject>().ToList();
        sb.Append("## Services\n\n");
        sb.Append(services.Count == 0 ? "The release changes no service's folders.\n\n"
            : string.Join("", services.Select(s => $"- {((bool)s["guessed"]! ? "🟡 " : "")}**{s["name"]}** ({string.Join(", ", s["folders"]!.AsArray().Select(f => $"`{f}`"))})\n")) + "\n");

        sb.Append("## What the checks can't see\n\n");
        foreach (var b in ReleaseDeps.BlindSpots) sb.Append($"- {char.ToUpperInvariant(b[0])}{b[1..]}\n");
        sb.Append('\n');
        ReleaseAi.CapLine(sb, state, record["ai"]!.AsObject());

        sb.Append(review is { Length: > 0 } ? review.TrimEnd() + "\n" : "_Phase 6's review of the branch wasn't run._\n");
        return sb.ToString();
    }

    /// <summary>A finding's choice in words (D627, D628).</summary>
    static string ChoiceWords(string choice, string ticket, string needs) => choice switch
    {
        "add" => $"add {needs} to the release",
        "hold" => $"hold {ticket} back",
        "without" => $"release {ticket} without {needs}'s change",
        "rewrite" => $"rewrite {ticket} onto the target without {needs}",
        _ => choice,
    };

    static List<JsonObject> TargetOnly(string top, string target, string source)
    {
        var side = ReleaseGit.OneSide(top, target, source, right: false).Where(c => !c.Equivalent).Select(c => c.Sha).ToList();
        return [.. side.Select(sha =>
        {
            var parts = ReleaseGit.RunOrFail(top, "log", "-1", "--format=%s", sha).Trim();
            return new JsonObject { ["short"] = ReleaseBuild.Short(sha), ["subject"] = parts, ["tickets"] = new JsonArray() };
        })];
    }

    static List<string> AccessLines(string root, string from, string to)
    {
        var text = ReleaseGit.Run(root, ["diff", "--relative", "--no-color", "--no-ext-diff", "-U0", from, to]) ?? "";
        var result = new List<string>();
        string? file = null;
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("+++ ", StringComparison.Ordinal)) file = line == "+++ /dev/null" ? null : line[6..];
            else if (line.StartsWith("--- ", StringComparison.Ordinal)) file ??= line == "--- /dev/null" ? null : line[6..];
            else if (file is not null && line.Length > 1 && line[0] is '+' or '-' && AccessLine().IsMatch(line) && !ConfigFile().IsMatch(file))
                result.Add($"`{file}` {(line[0] == '+' ? "adds" : "removes")} `{line[1..].Trim()}`");
        }
        return result;
    }

    static string Title(JsonObject t) => (string?)t["title"] is { Length: > 0 } title ? $" {title}" : "";

    static string Keys(JsonNode? tickets)
    {
        var list = tickets?.AsArray().Select(t => (string)t!).ToList() ?? [];
        return list.Count == 0 ? "" : $" ({string.Join(", ", list)})";
    }

    static string Quote(JsonNode? lines)
    {
        var list = lines?.AsArray().Select(l => (string)l!).ToList() ?? [];
        return list.Count == 0 ? "nothing" : string.Join(" / ", list.Take(4).Select(l => $"`{l.Trim()}`")) + (list.Count > 4 ? $" and {list.Count - 4} more line(s)" : "");
    }

    static string Lines(JsonNode r) => (int)r["count"]! switch
    {
        0 => "(no line on the branch)",
        1 => $"line {r["from"]}",
        _ => $"lines {r["from"]}–{r["to"]}",
    };

    /// <summary>The record's Markdown twin: its facts, then the release check. Made from the JSON alone, so the two always agree.</summary>
    public static string Markdown(JsonObject record)
    {
        var sb = new StringBuilder();
        var branch = record["branch"]!;
        var mr = record["mr"]!;
        sb.Append($"# {mr["title"]}\n\n<!-- Made by Stangent from the JSON beside it (contract release-record v1). -->\n\n");
        sb.Append($"| | |\n|---|---|\n");
        sb.Append($"| Kind | {record["kind"]} |\n");
        sb.Append($"| Target | `{record["target"]!["ref"]}` at `{ReleaseBuild.Short((string)record["target"]!["commit"]!)}` |\n");
        sb.Append($"| Source | `{record["source"]!["ref"]}` at `{ReleaseBuild.Short((string)record["source"]!["commit"]!)}` |\n");
        sb.Append($"| Branch | `{branch["name"]}`, `{ReleaseBuild.Short((string)branch["base"]!)}` → `{ReleaseBuild.Short((string)branch["head"]!)}` |\n");
        sb.Append($"| MR | {((int?)mr["number"] is { } n ? $"[!{n}]({mr["url"]})" : "not opened yet")} |\n");
        var ins = string.Join(", ", record["tickets"]!.AsArray().Where(t => (bool)t!["in"]!).Select(t => (string)t!["key"]!));
        var outs = string.Join(", ", record["tickets"]!.AsArray().Where(t => !(bool)t!["in"]!).Select(t => (string)t!["key"]!));
        var services = string.Join(", ", record["services"]!.AsArray().Select(s => ((bool)s!["guessed"]! ? "🟡 " : "") + (string)s!["name"]!));
        sb.Append($"| Tickets | {(ins.Length > 0 ? ins : "none")} in; {(outs.Length > 0 ? outs : "none")} out |\n");
        sb.Append($"| Services | {(services.Length > 0 ? services : "none")} |\n");
        sb.Append($"| Tests | {((bool)record["tests"]!["passed"]! ? "passed" : "failed")} |\n");
        sb.Append($"| Built | {record["dates"]!["built"]} |\n");
        sb.Append($"| Merged | {(string?)record["dates"]!["merged"] ?? "not yet"}{((string?)record["mergedBy"] is { } by ? $" by {by}" : "")} |\n");
        sb.Append($"| Deploy | {record["deploy"]!["result"]} |\n");
        if (record["promotes"] is JsonObject p)
            sb.Append($"| Promotes | `{p["branch"]}`{((string?)p["record"] is { } r ? $" ({r})" : "")}: {((bool)p["sameAsTested"]! ? "same changes as tested" : $"{p["differences"]!.AsArray().Count} difference(s)")} |\n");
        sb.Append('\n').Append((string)mr["description"]!);
        return sb.ToString();
    }

    /// <summary>Writes the record and its twin; the file a record of the same branch already has is kept, else the date's next
    /// free <c>local</c> name. Returns its path from the repo's root.</summary>
    public static string Write(StangentRepo repo, JsonObject record, string date)
    {
        var target = (string)record["target"]!["ref"]!;
        var folder = Path.Combine(repo.Root, "specs", "releases", target[(target.LastIndexOf('/') + 1)..]);
        Directory.CreateDirectory(folder);
        var branch = (string)record["branch"]!["name"]!;
        var existing = Directory.GetFiles(folder, "*.json").FirstOrDefault(f => Read(f)?["branch"]?["name"]?.GetValue<string>() == branch);
        var path = existing;
        for (var n = 1; path is null; n++)
        {
            var candidate = Path.Combine(folder, $"{date}-local{(n == 1 ? "" : $"-{n}")}.json");
            if (!File.Exists(candidate)) path = candidate;
        }
        File.WriteAllText(path, CanonicalJson.Serialize(record));
        File.WriteAllText(Path.ChangeExtension(path, ".md"), Markdown(record));
        return Path.GetRelativePath(repo.Root, path).Replace('\\', '/');
    }

    /// <summary>The record of the release built on <paramref name="branch"/> (into <paramref name="target"/> when given), and its path
    /// from the repo's root: in the checkout, else on the records branch as last fetched (D625, D637 (4)).</summary>
    public static (string Path, JsonObject Record)? FindByBranch(string root, string branch, string? target = null)
    {
        var dir = Path.Combine(root, "specs", "releases");
        if (Directory.Exists(dir))
            foreach (var f in Directory.GetFiles(dir, "*.json", SearchOption.AllDirectories).Order(O))
                if (Read(f) is { } r && r["branch"]?["name"]?.GetValue<string>() == branch && (target is null || r["target"]?["ref"]?.GetValue<string>() == target))
                    return (Path.GetRelativePath(root, f).Replace('\\', '/'), r);
        return ReleaseGit.Run(root, ["rev-parse", "--verify", "--quiet", ReleaseRecords.RemoteRef]) is null ? null
            : ReleaseRecords.Find(root, ReleaseRecords.RemoteRef, branch, target);
    }

    static JsonObject? Read(string path)
    {
        try { return JsonNode.Parse(File.ReadAllText(path)) as JsonObject; }
        catch (System.Text.Json.JsonException) { return null; }
    }
}
