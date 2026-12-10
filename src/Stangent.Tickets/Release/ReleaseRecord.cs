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

    public static JsonObject Build(StangentRepo repo, JsonObject state, string head, JsonObject tests, ReleaseBuild.BranchReview? review, DateTimeOffset now)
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
        var record = Build(repo, state, (string)state["head"]!, tests, SavedReview(state), built);
        Write(repo, record, (string)state["date"]!);
    }

    /// <summary>Phase 6's review as the build saved it. A state saved before bar 6 has no headline: its review shows open, never
    /// folded shut over something it found (fresh check).</summary>
    internal static ReleaseBuild.BranchReview? SavedReview(JsonObject state)
    {
        if ((string?)state["reviewText"] is not { } text) return null;
        var summary = (string?)state["reviewSummary"];
        return new(text, summary, (string?)state["reviewStale"],
            (bool?)state["reviewFound"] ?? summary is null || !summary.StartsWith("Nothing found", StringComparison.Ordinal));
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

    /// <summary>Between the release check's head (what goes, what to do) and its body: hidden in the rendered MR; a shared
    /// promotion keeps the body and writes its own head (bar 6).</summary>
    public const string BodyMarker = "<!-- stangent: the release check's details -->";

    /// <summary>The release check in Markdown (the MR's description), laid out for a person reading it (bar 6): the suite's
    /// result (D619), a summary of what goes and what doesn't, what to do next; then what each ticket changes, what was held back
    /// and why, anything else found; the checks that found nothing, the blind spots and how it was built folded at the end.</summary>
    static string Check(StangentRepo repo, JsonObject state, JsonObject record, string top, List<string> changed, ReleaseBuild.BranchReview? review)
    {
        var sb = new StringBuilder();
        var target = (string)state["target"]!["ref"]!;
        var source = (string)state["source"]!["ref"]!;
        var plan = state["plan"] as JsonObject;
        var commits = record["commits"]!.AsArray().OfType<JsonObject>().ToList();
        var decisions = record["decisions"]!.AsArray().OfType<JsonObject>().ToList();
        var against = record["promotes"] is JsonObject pr
            ? (bool)pr["sameAsTested"]! ? $"Same changes as tested on `{pr["branch"]}`{((string?)pr["record"] is { } recPath ? $" (`{recPath}`)" : "")}"
                : $"⚠ {pr["differences"]!.AsArray().Count} difference(s) from what was tested on `{pr["branch"]}`: below"
            : null;
        sb.Append(Head(record, review?.Stale, against));
        sb.Append(BodyMarker).Append("\n\n");

        if (record["promotes"] is JsonObject p && !(bool)p["sameAsTested"]!)
        {
            sb.Append("## Against what was tested\n\n");
            sb.Append($"⚠ Not the same as tested on `{p["branch"]}`:\n\n");
            foreach (var d in p["differences"]!.AsArray().OfType<JsonObject>())
            {
                var keys = Keys(d["tickets"]);
                if ((string)d["what"]! == "dropped") { sb.Append($"- `{ReleaseBuild.Short((string)d["from"]!)}`{keys} isn't here.\n"); continue; }
                foreach (var f in d["files"]!.AsArray().OfType<JsonObject>())
                    sb.Append($"- `{ReleaseBuild.Short((string)d["from"]!)}`{keys}, `{f["path"]}`: tested adds {Quote(f["tested"])}, this branch adds {Quote(f["here"])}.\n");
            }
            sb.Append('\n');
            if ((string?)p["record"] is { } r) sb.Append($"Tested release: `{r}`.\n\n");
        }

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
                // Bar 6: the decision and the AI's pick apart, as for a held-back ticket, so the pick never reads as what was done.
                sb.Append($"- **`{c["short"]}`{Keys(c["tickets"])} clashed with {ReleaseConflict.WithWords((string)c["with"]!, target)}**");
                if (last is not null) sb.Append($" (`{last["short"]}`{Keys(last["tickets"])})");
                sb.Append($" in {string.Join(", ", places)}.\n");
                sb.Append($"  - **Decided when the release was built:** {choice}.\n");
                if (c["advice"]?["recommendation"] is JsonObject rec)
                {
                    var what = (string?)c["choices"]?.AsArray().OfType<JsonObject>().FirstOrDefault(x => (string)x["choice"]! == (string)rec["choice"]!)?["what"] ?? (string)rec["choice"]!;
                    sb.Append((string)rec["choice"]! == (string)c["choice"]!
                        ? $"  - **AI recommended the same:** {ReleaseAi.Reasoned(rec, Lower(what))}\n"
                        : $"  - **AI's other suggestion (not taken):** {ReleaseAi.Reasoned(rec, Lower(what))}\n");
                }
            }
            sb.Append('\n');
        }

        // What was held back, each with why (D627): code's finding, the person's decision, the AI's suggestion beside it.
        var outs = record["tickets"]!.AsArray().OfType<JsonObject>().Where(t => !(bool)t["in"]!).ToList();
        var dropped = (state["dropped"] as JsonArray ?? []).OfType<JsonObject>().Where(d => d["dependants"]!.AsArray().Count > 0).ToList();
        if (outs.Count > 0)
        {
            sb.Append("## Held back\n\n");
            foreach (var t in outs)
            {
                var key = (string)t["key"]!;
                sb.Append($"### {key}{Title(t)} (stays on `{source}`)\n\n");
                var held = decisions.FirstOrDefault(d => (string)d["ticket"]! == key);
                if (held is null) sb.Append($"- **Why left out:** {t["why"]}\n");
                else
                {
                    sb.Append($"- **Why:** {Needs(held, target)}\n");
                    sb.Append((string?)held["rewrite"] switch
                    {
                        "rejected" => $"- **Decided when the release was built:** rewrite it onto `{target}` by AI, with the note \"{held["why"]}\"; the rewrite wasn't taken, so it's held back. Settled; nothing to answer.\n",
                        // RL.3: never offered; the ticket's own why holds the adapter's words.
                        "notPossible" => $"- **Decided when the release was built:** rewrite it onto `{target}` by AI, with the note \"{held["why"]}\"; {t["why"]}. So it's held back. Settled; nothing to answer.\n",
                        _ => $"- **Decided when the release was built:** held back, with the note \"{held["why"]}\". Settled; nothing to answer.\n",
                    });
                    if (held["recommendation"] is JsonObject rec)
                    {
                        var words = ChoiceWords((string)rec["choice"]!, key, (string)held["needs"]!);
                        sb.Append((string)rec["choice"]! == "hold"
                            ? $"- **AI recommended the same:** {ReleaseAi.Reasoned(rec, words)}\n"
                            : $"- **AI's other suggestion (not taken):** {ReleaseAi.Reasoned(rec, words)}\n");
                    }
                }
                foreach (var d in dropped.Where(d => (string)d["key"]! == key))
                    sb.Append($"- **Read these:** after it, {string.Join(", ", d["dependants"]!.AsArray().Select(x => (string)x!))} {ReleaseBuild.Verb(d["dependants"]!.AsArray().Count)} the same files.\n");
                sb.Append('\n');
            }
        }

        // Tickets released despite a finding (released without the left-out one, or rewritten), and a check that couldn't run.
        var released = decisions.Where(d => outs.All(t => (string)t["key"]! != (string)d["ticket"]!)).ToList();
        // A back-merge never runs the dependency check; saying so on every one is a worry with nothing to do (fresh check).
        var skipped = (string)state["kind"]! == "backMerge" ? null : plan?["dependencies"]?["skipped"];
        if (released.Count > 0 || skipped is not null)
        {
            sb.Append("## Dependencies between tickets\n\n");
            if (skipped is not null) sb.Append($"⚠ Not checked: {skipped}.\n");
            foreach (var d in released)
            {
                var done = (string)d["choice"]! switch
                {
                    "rewrite" => (string?)d["rewrite"] == "accepted"
                        ? "released without it, its change rewritten onto the target by AI and accepted" : "to be rewritten onto the target by AI",
                    _ => "released without it",
                };
                sb.Append($"- **{d["ticket"]} needs {d["needs"]}** ({d["kind"]}): {done}, because {d["why"]}.");
                if (d["recommendation"] is JsonObject rec) sb.Append($" {ReleaseAi.Recommended(rec, ChoiceWords((string)rec["choice"]!, (string)d["ticket"]!, (string)d["needs"]!))}.");
                sb.Append('\n');
            }
            sb.Append('\n');
        }

        if (record["migrations"] is JsonArray { Count: > 0 } || plan?["migrations"]?["outOfOrder"] is JsonArray { Count: > 0 })
        {
            sb.Append("## Migrations\n\n");
            foreach (var m in record["migrations"]!.AsArray().OfType<JsonObject>())
                sb.Append($"- {m["number"]}: {string.Join(", ", m["files"]!.AsArray().Select(f => $"`{f}`"))}{Keys(m["tickets"])}\n");
            foreach (var m in plan?["migrations"]?["outOfOrder"]?.AsArray().OfType<JsonObject>() ?? [])
                sb.Append($"- ⚠ {m["what"]}\n");
            sb.Append('\n');
        }

        var nothing = new List<string>();
        var configs = changed.Where(f => ConfigFile().IsMatch(f)).ToList();
        var access = AccessLines(Path.Combine(top, (string)state["prefix"]!), (string)state["base"]!, (string)record["branch"]!["head"]!);
        if (configs.Count == 0 && access.Count == 0) nothing.Add("No config file changes, and no changed line looks like an access rule.");
        else
        {
            sb.Append("## Config and access\n\n");
            if (configs.Count > 0) sb.Append($"Config files changed: {string.Join(", ", configs.Select(f => $"`{f}`"))}.\n");
            if (access.Count > 0)
            {
                sb.Append("🟡 Changed lines that look like access rules (found by their words, not checked):\n\n");
                foreach (var a in access.Take(20)) sb.Append($"- {a}\n");
                if (access.Count > 20) sb.Append($"- and {access.Count - 20} more\n");
            }
            sb.Append('\n');
        }
        if (decisions.Count == 0 && skipped is null && plan is not null && (string)state["kind"]! != "backMerge") nothing.Add("No released ticket uses code a left-out one wrote.");

        // A repo of one service (or none named) says nothing worth an open section: it goes with how the release was built.
        var services = record["services"]!.AsArray().OfType<JsonObject>().ToList();
        var serviceLines = services.Select(s => $"{((bool)s["guessed"]! ? "🟡 " : "")}**{s["name"]}**{Folders(s)}").ToList();
        if (services.Count > 1 || services.Any(s => !(bool)s["guessed"]!))
            sb.Append("## Services touched\n\n").Append(string.Concat(serviceLines.Select(l => $"- {l}\n"))).Append('\n');

        var targetOnly = plan?["targetOnly"]?.AsArray().OfType<JsonObject>().ToList()
            ?? TargetOnly(top, (string)state["target"]!["commit"]!, (string)state["source"]!["commit"]!);
        if (targetOnly.Count > 0)
        {
            // Bar 6: read twice as part of the release; it moves nothing, so it says so and which way a back-merge goes.
            sb.Append($"## Optional, not part of this release: `{target}` → `{source}`\n\n");
            sb.Append($"`{source}` is missing {targetOnly.Count} change(s) already on `{target}`. This release doesn't move them:\n\n");
            foreach (var c in targetOnly) sb.Append($"- `{c["short"]}` {c["subject"]}{Keys(c["tickets"])}\n");
            sb.Append($"\nUntil `{source}` has them, a later ticket that touches the same lines will clash on its way to `{target}`. To copy them " +
                $"`{target}` → `{source}`: `stangent release back-merge --from {target} --into {source}` (a separate MR into `{source}`).\n\n");
        }

        if (review is { Found: true }) sb.Append(review.Markdown.TrimEnd()).Append("\n\n");
        sb.Append("## Details\n\n");
        if (review is { Found: false })
            Fold(sb, review.Summary is { } s ? $"Stangent review: {Lower(s.TrimEnd('.'))}" : "Stangent review of the branch", review.Markdown.TrimEnd());
        else if (review is null) Fold(sb, "Stangent review: not run", "_Phase 6's review of the branch wasn't run._");
        if (nothing.Count > 0) Fold(sb, "Checked, nothing found", string.Join("\n", nothing.Select(n => $"- {n}")));
        Fold(sb, "What Stangent can't see (check these yourself if the change could touch them)",
            string.Join("\n", ReleaseDeps.BlindSpots.Select(b => $"- {char.ToUpperInvariant(b[0])}{b[1..]}")));
        var how = new StringBuilder();
        how.Append($"- Cut from `{state["baseRef"]}` at `{ReleaseBuild.Short((string)state["base"]!)}`; {commits.Count} commit(s) cherry-picked from `{source}`, " +
            "each naming the commit it came from (`git cherry-pick -x`).\n");
        if (services.Count <= 1 && services.All(s => (bool)s["guessed"]!))
            how.Append(services.Count == 0 ? "- Services: the release changes no service's folders.\n" : $"- Services: {serviceLines[0]}\n");
        var cap = new StringBuilder();
        ReleaseAi.CapLine(cap, state, record["ai"]!.AsObject());
        how.Append($"- {cap.ToString().Trim()}");
        Fold(sb, "How this release was built", how.ToString());
        return sb.ToString();
    }

    /// <summary>The check's head (bar 6), made from the record alone so a shared promotion can write its own: the title, the
    /// suite's result, the summary table, what to do next, the ⚠ line of a review made against an older target.</summary>
    internal static string Head(JsonObject record, string? stale, string? against)
    {
        var sb = new StringBuilder();
        var kind = (string)record["kind"]!;
        var target = (string)record["target"]!["ref"]!;
        var source = (string)record["source"]!["ref"]!;
        var branch = (string)record["branch"]!["name"]!;
        var tests = record["tests"]!;
        var tickets = record["tickets"]!.AsArray().OfType<JsonObject>().ToList();
        var ins = tickets.Where(t => (bool)t["in"]!).ToList();
        var outs = tickets.Where(t => !(bool)t["in"]!).ToList();
        var commits = record["commits"]!.AsArray().OfType<JsonObject>().ToList();
        var decisions = record["decisions"]!.AsArray().OfType<JsonObject>().ToList();
        var rewritten = record["ai"]?["rewritten"]?.AsArray().Select(r => (string)r!["ticket"]!).ToHashSet(O) ?? [];
        var keys = string.Join(", ", ins.Select(t => (string)t["key"]!));
        sb.Append(kind == "backMerge"
            ? $"# Back-merge `{source}` into `{target}` (`{branch}`)\n\nThe changes on `{source}` that `{target}` lacks, compared by change, brought back so the next release's base holds them.\n\n"
            : $"# Release `{branch}` into `{target}`{(keys.Length > 0 ? ": " + keys : "")}\n\n");
        var passed = (bool)tests["passed"]!;
        sb.Append($"{(passed ? "✅" : "❌")} **Tests:** {tests["summary"]}");
        if (tests["failed"] is JsonArray { Count: > 0 } failed) sb.Append($" Failing: {string.Join(", ", failed.Take(10).Select(f => $"`{f}`"))}{(failed.Count > 10 ? $" and {failed.Count - 10} more" : "")}.");
        sb.Append("\n\n");

        // A labelled list, not a table: a two-column table needs a header row, which GitHub draws as an empty box (bar 6's read).
        sb.Append("## Summary\n\n");
        var going = ins.Select(t =>
        {
            var n = t["commits"]!.AsArray().Count;
            return $"{t["key"]}{Title(t)} ({n} commit{(n == 1 ? "" : "s")}{(rewritten.Contains((string)t["key"]!) ? ", ⚠ rewritten by AI" : "")})";
        }).ToList();
        var loose = commits.Where(c => c["tickets"]!.AsArray().Count == 0).Select(c => $"`{c["short"]}`").ToList();
        if (loose.Count > 0) going.Add($"{string.Join(", ", loose)}, naming no ticket");
        // A title or reason with a line break would end its item early (fresh check): each kept on one line.
        sb.Append($"- **Going out:** {(going.Count > 0 ? string.Join(", ", going.Select(OneLine)) : "nothing")}\n");
        if (outs.Count == 1) sb.Append($"- **Not going:** {OneLine(NotGoing(outs[0], decisions, outs, source))}\n");
        else if (outs.Count > 1)
            sb.Append("- **Not going:**\n").Append(string.Concat(outs.Select(t => $"  - {OneLine(NotGoing(t, decisions, outs, source))}\n")));
        if (record["conflicts"]!.AsArray().Count is > 0 and var nc)
            sb.Append($"- **Conflicts:** {nc}, settled when it was built: below\n");
        if (against is not null) sb.Append($"- **Against what was tested:** {OneLine(against)}\n");
        sb.Append('\n');

        sb.Append("## What to do next\n\n").Append(Steps(record, loose.Count));
        if (stale is not null) sb.Append(stale).Append("\n\n");
        return sb.ToString();
    }

    /// <summary>What to do next, numbered, from where the release stands (bar 6): before its merge, fix failing tests and merge;
    /// after, the deploy and the tracker, or a failed deploy to look into; a record shows the step it is at now, never "merge"
    /// again (bar 6's read). The held-back tickets' way out, last.</summary>
    internal static string Steps(JsonObject record, int loose = -1)
    {
        var sb = new StringBuilder();
        var kind = (string)record["kind"]!;
        var target = (string)record["target"]!["ref"]!;
        var source = (string)record["source"]!["ref"]!;
        var branch = (string)record["branch"]!["name"]!;
        var tickets = record["tickets"]!.AsArray().OfType<JsonObject>().ToList();
        var outs = tickets.Where(t => !(bool)t["in"]!).ToList();
        var keys = string.Join(", ", tickets.Where(t => (bool)t["in"]!).Select(t => (string)t["key"]!));
        var commits = record["commits"]!.AsArray().OfType<JsonObject>().ToList();
        if (loose < 0) loose = commits.Count(c => c["tickets"]!.AsArray().Count == 0);
        var decisions = record["decisions"]!.AsArray().OfType<JsonObject>().ToList();
        var merged = (string?)record["dates"]?["merged"];
        var deploy = (string?)record["deploy"]?["result"] ?? "unknown";
        var step = 1;
        if (merged is null)
        {
            if (!(bool)record["tests"]!["passed"]!) sb.Append($"{step++}. **Fix the failing tests first:** the branch isn't ready to merge.\n");
            var carries = keys.Length == 0 ? $"{commits.Count} commit(s)" : loose == 0 ? $"{keys} only" : $"{keys}, plus {loose} commit(s) naming no ticket";
            sb.Append($"{step++}. **Read and merge this MR into `{target}`.** It carries {carries}." +
                (kind == "backMerge" ? "\n" : $" Your pipeline deploys `{target}` after the merge.\n"));
            if (kind != "backMerge")
                sb.Append($"{step++}. **After the deploy,** `stangent release status` reads its result. If it passed, `stangent release tickets --branch {branch}` " +
                    "shows the ticket updates and posts them on your yes.\n");
        }
        else if (kind == "backMerge") sb.Append($"{step++}. **Nothing left:** merged into `{target}` {merged}.\n");
        else
        {
            var link = (string?)record["deploy"]?["url"] is { } url ? $" ([the run]({url}))" : "";
            sb.Append(deploy switch
            {
                "failed" => $"{step++}. **The deploy failed{link}:** find out why and fix it, then release again. The tracker isn't told about a failed deploy.\n",
                "passed" when record["jira"] is JsonObject told => $"{step++}. **Nothing left:** deployed, and the tracker was told by {told["by"]} at {told["at"]}.\n",
                "passed" => $"{step++}. **Deployed{link}.** `stangent release tickets --branch {branch}` shows the ticket updates and posts them on your yes.\n",
                _ => $"{step++}. **Wait for the deploy:** `stangent release status` reads its result.\n",
            });
        }
        if (kind == "release" && outs.Count > 0)
        {
            var later = outs.Select(t => (string)t["key"]!)
                .Concat(decisions.Where(d => outs.Any(t => (string)t["key"]! == (string)d["ticket"]!)).Select(d => (string)d["needs"]!))
                .Distinct(O).Order(O).ToList();
            sb.Append($"{step++}. **To ship what was held back later,** release it with what it needs: `stangent release plan {string.Join(" ", later)} --source {source} --to {target}`.\n");
        }
        return sb.Append('\n').ToString();
    }

    /// <summary>One held-back ticket in the summary: where it stays and why, in a few words; a ticket it needs that wasn't asked
    /// for is named as staying too, never as held back (bar 6).</summary>
    static string NotGoing(JsonObject t, List<JsonObject> decisions, List<JsonObject> outs, string source)
    {
        var key = (string)t["key"]!;
        if (decisions.FirstOrDefault(d => (string)d["ticket"]! == key) is not { } d) return $"{key} stays on `{source}`: {t["why"]}";
        var needs = (string)d["needs"]!;
        return $"{key} stays on `{source}`: it needs {needs}, " + (outs.Any(x => (string)x["key"]! == needs) ? "which is held back too." : "which wasn't asked for and stays there too.");
    }

    /// <summary>A finding in plain words (D620): what the held-back ticket needs from the left-out one.</summary>
    static string Needs(JsonObject d, string target) => (string)d["kind"]! == "added"
        ? $"it uses code that {d["needs"]} adds. Without {d["needs"]} it won't build."
        : $"it relies on a change {d["needs"]} makes. Without {d["needs"]} it runs on `{target}`'s older version.";

    static string Folders(JsonObject s)
    {
        var folders = s["folders"]!.AsArray().Select(f => (string?)f ?? "").Where(f => f.Length > 0).ToList();
        return folders.Count == 0 ? "" : $" ({string.Join(", ", folders.Select(f => $"`{f}`"))})";
    }

    /// <summary>A closed section; GitHub and GitLab both render Markdown inside it after a blank line.</summary>
    static void Fold(StringBuilder sb, string summary, string body) =>
        sb.Append($"<details><summary>{summary}</summary>\n\n{body}\n\n</details>\n\n");

    static string OneLine(string s) => s.ReplaceLineEndings(" ");

    static string Lower(string s) => s.Length > 1 && char.IsUpper(s[0]) && char.IsLower(s[1]) ? char.ToLowerInvariant(s[0]) + s[1..] : s;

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
        sb.Append($"| Fact | |\n|---|---|\n");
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
        sb.Append($"| Status read | {(StatusRead(record) is { } read ? read : (int?)mr["number"] is null ? "not yet: `stangent release status` reads it once its MR is open" : "not yet: `stangent release status` reads it")} |\n");
        if (record["promotes"] is JsonObject p)
            sb.Append($"| Promotes | `{p["branch"]}`{((string?)p["record"] is { } r ? $" ({r})" : "")}: {((bool)p["sameAsTested"]! ? "same changes as tested" : $"{p["differences"]!.AsArray().Count} difference(s)")} |\n");
        sb.Append('\n').Append(Current(record));
        return sb.ToString();
    }

    /// <summary>When <c>release status</c> last read the record (RL.4), as "2026-12-08 14:02 UTC"; null when never. A date, not
    /// "2 days ago": the text is committed, and an age would be wrong the day after.</summary>
    internal static string? StatusRead(JsonObject record) =>
        (string?)record["dates"]?["statusRead"] is { } at && DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t)
            ? t.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC" : null;

    /// <summary>The check with its next steps as they stand now (bar 6's read: a merged release with a failed deploy said "merge
    /// this MR"); a check written before bar 6 has no such section and is kept as it is.</summary>
    static string Current(JsonObject record)
    {
        var description = (string)record["mr"]!["description"]!;
        const string heading = "## What to do next\n\n";
        var at = description.IndexOf(heading, StringComparison.Ordinal);
        var end = at < 0 ? -1 : description.IndexOf("\n\n", at + heading.Length, StringComparison.Ordinal);
        return end < 0 ? description : description[..(at + heading.Length)] + Steps(record) + description[(end + 2)..];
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
