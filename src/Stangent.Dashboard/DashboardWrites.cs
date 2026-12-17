using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Spec.Fsd;
using Stangent.Spec.Groups;
using Stangent.Spec.Tests;
using Stangent.Tickets;
using Stangent.Tickets.EdgeCases;

namespace Stangent.Dashboard;

/// <summary>
/// What the dashboard writes (D705): a PM's answer from the truth map page, the FSD's new words, and Save, one commit.
/// Each goes through the code the CLI already runs (<c>fsd rule</c>, <c>fsd write</c>, <c>fsd-write-run.sh</c>,
/// <c>fsd check</c>, <c>fsd rulings-check</c>), so the page decides nothing (D18). D708: the Tests page's priorities and
/// edge-case answers through <c>tests answer</c>'s code, saved on their own. One write at a time; nothing
/// outside <c>specs/fsd/&lt;doc&gt;/</c> (or, for the Tests page, <c>specs/tests/answers.yaml</c>) is committed, and
/// nothing is pushed.
/// </summary>
public sealed class DashboardWrites(string repoRoot, Func<StangentRepo, IIssueTracker>? openTracker = null) : IDisposable
{
    /// <summary>Points at a folder holding <c>fsd-write-run.sh</c>, when the plugin's scripts aren't beside this build.</summary>
    public const string ScriptsVariable = "STANGENT_PLUGIN_SCRIPTS";

    readonly object gate = new();
    readonly Dictionary<string, DraftJob> drafts = new(StringComparer.Ordinal);

    sealed class DraftJob
    {
        public required Process Process;
        public required string Started;
        public required double Cap;
        public string State = "running";
        public string? Line;
        public string? Error;
        public int? Exit;
    }

    StangentRepo Repo() => StangentRepo.Discover(repoRoot);

    static StangentException Busy() => new("busy", "The AI is still drafting the FSD's words; try again when it has finished.", ExitCodes.Failed);

    void EnsureIdle(string doc)
    {
        if (drafts.TryGetValue(doc, out var job) && job.State == "running") throw Busy();
    }

    // ---- answers ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The PM's answer to one question, or to each question of a group the page shows as one (listed controls). Written
    /// as <c>fsd rule</c> writes it, against the map the page was built from (<paramref name="mapId"/>), then the truth map
    /// is rebuilt so the page shows it, "Not saved yet". Nothing is committed.
    /// </summary>
    public JsonObject Rule(string doc, IReadOnlyList<int> questions, string? answer, string? words, string? mapId, bool takeOut = false, string? section = null)
    {
        if (questions.Count == 0) throw new StangentException("bad_answer", "Say which question the answer is for.", ExitCodes.Usage);
        if (string.IsNullOrWhiteSpace(mapId))
            throw new StangentException("map_rebuilt", "The page didn't say which truth map it showed: reload it, then answer again.", ExitCodes.Usage);
        lock (gate)
        {
            EnsureIdle(doc);
            var repo = Repo();
            var said = new JsonArray();
            foreach (var n in questions.Distinct())
                said.Add((JsonNode)(string)PmAnswers.Apply(repo, doc, n, answer, words, null, mapId, takeOut, section)["summary"]!);
            return new JsonObject { ["said"] = said, ["rebuilt"] = Rebuild(repo, doc) };
        }
    }

    /// <summary><c>fsd rulings-check</c>: the truth map again, so the page shows what was written. Problems are said, not thrown:
    /// what was written stays written.</summary>
    static JsonObject Rebuild(StangentRepo repo, string doc)
    {
        var report = TruthMap.Check(repo, doc, out var ok);
        return new JsonObject
        {
            ["ok"] = ok,
            ["problems"] = ok ? new JsonArray() : (report["problems"]?.DeepClone() ?? new JsonArray()),
        };
    }

    // ---- what waits to be saved ---------------------------------------------------------------------------------------

    /// <summary>
    /// Where saving stands, read only: answers not committed (from the truth map, whose who-and-when comes from git), the
    /// files under <c>specs/fsd/&lt;doc&gt;/</c> a save would commit, the rulings still waiting to become FSD words, the
    /// branch and the git name a save would use, and the AI draft, if one runs.
    /// </summary>
    public JsonObject Changes(string doc)
    {
        var root = repoRoot;
        var map = JsonNode.Parse(File.ReadAllText(TruthMap.JsonPath(root, doc)))!.AsObject();
        var mapEntries = (map["sections"] as JsonArray ?? []).OfType<JsonObject>().SelectMany(s => (s["entries"] as JsonArray ?? []).OfType<JsonObject>())
            .Concat((map["undocumented"] as JsonArray ?? []).OfType<JsonObject>()).ToList();
        var unsaved = mapEntries.Count(e => (bool?)e["committed"] == false)
            + (map["sections"] as JsonArray ?? []).OfType<JsonObject>().Count(s => (bool?)s["matches"]?["committed"] == false);

        var files = new JsonArray();
        foreach (var line in (Git(root, ["status", "--porcelain=v1", "--untracked-files=all", "--", .. SavePaths(root, doc, existingOnly: false)]) ?? "")
                     .Split('\n', StringSplitOptions.RemoveEmptyEntries))
            if (line.Length > 3) files.Add((JsonNode)line[3..].Trim().Trim('"'));

        // What `fsd write` would write now: the PM's own words on a difference, or a sentence to take out (Save writes both, D760), code
        // no section covers (a section to pick), and rulings that the app is right with no sentence yet (an AI can draft those, paid).
        int own = 0, toDraft = 0;
        var toPlace = new JsonArray();
        var ownFrom = new JsonArray();
        var (file, _) = Rulings.Load(root, doc);
        var homeOf = FsdWrite.Homes(Repo(), doc);
        foreach (var e in file?.All.Where(FsdWrite.WaitingToWrite) ?? [])
        {
            // D764, D782: one listed under a section goes into it at the save; only what sits under none is asked about.
            if (e.IsUndocumented && homeOf(e) is null)
            {
                var m = mapEntries.FirstOrDefault(x => (string?)x["key"]?["link"] == e.KeyLink && (string?)x["key"]?["page"] == e.KeyPage && (string?)x["key"]?["section"] == e.KeySection && (string?)x["state"] == "undocumented");
                toPlace.Add((JsonNode)new JsonObject
                {
                    ["question"] = (int?)m?["n"], ["title"] = (string?)m?["link"]?["title"] ?? e.Link.Title, ["words"] = e.Statement,
                    ["page"] = e.PageAddress,
                });
            }
            else if (FsdWrite.NeedsSentence(e)) toDraft++;
            else
            {
                own++;
                // Whose ruling each one is, so a PM sees an older saved ruling going in beside their own answer.
                var m = mapEntries.FirstOrDefault(x => (string?)x["key"]?["section"] == e.KeySection && (string?)x["key"]?["quote"] == e.KeyQuote
                    && (e.KeyQuote is not null || (string?)x["key"]?["link"] == e.KeyLink && (string?)x["key"]?["page"] == e.KeyPage));
                var where = (map["sections"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(s => (string?)s["sectionId"] == homeOf(e));
                ownFrom.Add((JsonNode)new JsonObject
                {
                    ["where"] = where is null ? homeOf(e) : $"{(string?)where["section"]} {(string?)where["title"]}".Trim(),
                    ["by"] = (bool?)m?["committed"] == true ? (string?)m?["by"] : null, ["on"] = (bool?)m?["committed"] == true ? (string?)m?["on"] : null,
                    ["adds"] = e.IsUndocumented,
                });
            }
        }
        var sections = new JsonArray([.. (map["sections"] as JsonArray ?? []).OfType<JsonObject>()
            .Select(s => (JsonNode)new JsonObject { ["id"] = (string?)s["sectionId"], ["number"] = (string?)s["section"], ["title"] = (string?)s["title"] })]);

        var user = Git(root, ["config", "user.name"])?.Trim();
        JsonObject? draft;
        lock (gate) draft = DraftJson(doc);
        return new JsonObject
        {
            ["doc"] = doc, ["mapId"] = PmAnswers.MapId(map),
            ["unsavedAnswers"] = unsaved, ["files"] = files,
            ["words"] = new JsonObject { ["own"] = own, ["ownFrom"] = ownFrom, ["toPlace"] = toPlace, ["toDraft"] = toDraft, ["draftGuide"] = toDraft == 0 ? null : FsdWrite.DraftGuide(root, doc, toDraft), ["sections"] = sections },
            ["branch"] = Git(root, ["rev-parse", "--abbrev-ref", "HEAD"])?.Trim(),
            ["user"] = string.IsNullOrEmpty(user) ? null : user,
            ["draft"] = draft,
            ["aiScripts"] = ScriptsDir() is not null,
        };
    }

    // ---- the FSD's words ----------------------------------------------------------------------------------------------

    /// <summary>
    /// <c>fsd write</c> with no cost cap: the PM's own words written by code; with <paramref name="section"/> (and
    /// <paramref name="item"/>, the question's number), the words about code no section covers go at the end of that
    /// section. Never a guess, never paid. The truth map is rebuilt after a write.
    /// </summary>
    public JsonObject Words(string doc, string? section, int? item, string? mapId)
    {
        lock (gate)
        {
            EnsureIdle(doc);
            var repo = Repo();
            var (result, _) = FsdWrite.Run(repo, doc, null, string.IsNullOrWhiteSpace(section) ? null : section, item, mapId);
            if (result["written"]!.AsArray().Count > 0) result["rebuilt"] = Rebuild(repo, doc);
            return result;
        }
    }

    /// <summary>
    /// D762: the PM's answer on a whole feature the FSD leaves out (<c>feature:&lt;id&gt;</c>) or on one behaviour (<c>flow:&lt;id&gt;</c>):
    /// it stays and the FSD leaves it out, or it goes (<see cref="OwnRulings"/>). The third answer, a sentence, is <see cref="Place"/>.
    /// </summary>
    public JsonObject RuleOn(string doc, string? on, string? answer, string? mapId)
    {
        if (string.IsNullOrWhiteSpace(on) || string.IsNullOrWhiteSpace(answer)) throw new StangentException("bad_answer", "Say which feature the answer is for, and the answer.", ExitCodes.Usage);
        lock (gate)
        {
            EnsureIdle(doc);
            TestPages.CheckMapId(TestPages.Load(repoRoot), mapId);
            var repo = Repo();
            var result = OwnRulings.Apply(repo, doc, on.Trim(), answer);
            result["rebuilt"] = Rebuild(repo, doc);
            return result;
        }
    }

    /// <summary>
    /// D755: the PM's sentence about a behaviour no sentence mentions, into the section they picked (<see cref="FsdWrite.Place"/>),
    /// then the truth map rebuilt so the behaviour shows there. <paramref name="mapId"/> is the test map the page was built from.
    /// Nothing is committed.
    /// </summary>
    public JsonObject Place(string doc, string? flow, string? section, string? words, string? mapId)
    {
        if (string.IsNullOrWhiteSpace(flow) || string.IsNullOrWhiteSpace(section) || string.IsNullOrWhiteSpace(words))
            throw new StangentException("usage", "Pick a section and write the sentence first.", ExitCodes.Usage);
        lock (gate)
        {
            EnsureIdle(doc);
            TestPages.CheckMapId(TestPages.Load(repoRoot), mapId);
            var repo = Repo();
            var result = FsdWrite.Place(repo, doc, section.Trim(), flow.Trim(), words);
            result["rebuilt"] = Rebuild(repo, doc);
            return result;
        }
    }

    /// <summary>The plugin's scripts: <see cref="ScriptsVariable"/>, else a <c>plugin/scripts</c> above this build (a build
    /// from Stangent's own repo); null when neither has <c>fsd-write-run.sh</c>.</summary>
    public static string? ScriptsDir()
    {
        if (Environment.GetEnvironmentVariable(ScriptsVariable) is { Length: > 0 } set)
            return File.Exists(Path.Combine(set, "fsd-write-run.sh")) ? Path.GetFullPath(set) : null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var scripts = Path.Combine(dir.FullName, "plugin", "scripts");
            if (File.Exists(Path.Combine(scripts, "fsd-write-run.sh"))) return scripts;
        }
        return null;
    }

    /// <summary>
    /// The paid step (rule 9): the AI drafts the FSD's new sentence for each ruling that the app is right, under the cap
    /// the PM typed, through <c>fsd-write-run.sh</c> (headless Claude Code; code checks every draft). Runs in the
    /// background; <see cref="Changes"/> says how it stands. The truth map is rebuilt when it ends.
    /// </summary>
    public JsonObject StartDraft(string doc, string? maxCost)
    {
        if (!double.TryParse(maxCost, NumberStyles.Float, CultureInfo.InvariantCulture, out var cap) || cap <= 0 || cap > 100 || double.IsNaN(cap))
            throw new StangentException("usage", "Type a spending limit in dollars, more than 0 (for example 1).", ExitCodes.Usage);
        var scripts = ScriptsDir() ?? throw new StangentException("no_ai_scripts",
            $"This copy of Stangent can't find its AI scripts, so the page can't draft. Set {ScriptsVariable} to the plugin's scripts folder, or run `plugin/scripts/fsd-write-run.sh --max-cost {cap.ToString(CultureInfo.InvariantCulture)} {doc}` in a terminal.", ExitCodes.NotFound);
        lock (gate)
        {
            EnsureIdle(doc);
            var psi = new ProcessStartInfo("bash")
            {
                WorkingDirectory = repoRoot, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false,
            };
            foreach (var a in new[] { Path.Combine(scripts, "fsd-write-run.sh"), "--max-cost", cap.ToString(CultureInfo.InvariantCulture), doc }) psi.ArgumentList.Add(a);
            if (StangentCommand() is { } self) psi.Environment["STANGENT"] = self;
            var process = Process.Start(psi) ?? throw new StangentException("no_process", "The AI step couldn't be started.", ExitCodes.Failed);
            process.StandardInput.Close();
            var job = new DraftJob { Process = process, Started = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture), Cap = cap };
            drafts[doc] = job;
            _ = Task.Run(async () =>
            {
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync();
                var lines = (await stdout).Split('\n', StringSplitOptions.RemoveEmptyEntries);
                var err = (await stderr).Trim();
                lock (gate)
                {
                    job.Exit = process.ExitCode;
                    job.State = process.ExitCode == 0 ? "done" : "failed";
                    // The script's one line: <status>\t<doc>\twrite\t<summary>.
                    job.Line = lines.Length == 0 ? null : lines[^1].Split('\t') is { Length: >= 4 } parts ? parts[3] : lines[^1];
                    job.Error = err.Length == 0 ? null : err[Math.Max(0, err.Length - 600)..];
                    try { Rebuild(Repo(), doc); } catch (StangentException) { }
                }
            });
            return DraftJson(doc)!;
        }
    }

    JsonObject? DraftJson(string doc) => drafts.TryGetValue(doc, out var j)
        ? new JsonObject
        {
            ["state"] = j.State, ["started"] = j.Started, ["capUsd"] = j.Cap, ["exit"] = j.Exit, ["summary"] = j.Line, ["error"] = j.Error,
        }
        : null;

    /// <summary>How the script calls this same build: its own executable, or <c>dotnet stangent.dll</c> under <c>dotnet</c>.</summary>
    static string? StangentCommand()
    {
        var self = Environment.ProcessPath;
        if (self is null) return null;
        var name = Path.GetFileNameWithoutExtension(self);
        if (name.StartsWith("stangent", StringComparison.OrdinalIgnoreCase)) return self;
        var dll = Path.Combine(AppContext.BaseDirectory, "stangent.dll");
        return name.Equals("dotnet", StringComparison.OrdinalIgnoreCase) && File.Exists(dll) ? $"{self} {dll}" : null;
    }

    // ---- what saving approves, and Save -------------------------------------------------------------------------------

    /// <summary>
    /// <c>fsd check</c> (which gives a new heading its id, the only thing it writes) and each sentence of the chapters that
    /// changed against HEAD, old and new, with the heading it sits under; then (D760) each sentence Save itself will change, from
    /// the PM's words or their "take it out": exactly what Save commits (D380). Those aren't in the chapters yet, so an answer can
    /// still be undone. <c>notGoingIn</c>: the words that can't go in, with why.
    /// </summary>
    public JsonObject Review(string doc)
    {
        lock (gate)
        {
            EnsureIdle(doc);
            var check = FsdCheck.Run(Repo(), doc);
            var sentences = From(repoRoot, doc, Sentences(repoRoot, doc));
            var notGoingIn = new JsonArray();
            if ((bool)check["ok"]!)
            {
                var will = FsdWrite.Preview(Repo(), doc);
                foreach (var w in will["written"]!.AsArray().OfType<JsonObject>())
                    sentences.Add((JsonNode)new JsonObject
                    {
                        ["file"] = $"specs/fsd/{doc}/chapters/{(string?)w["file"]}", ["under"] = (string?)w["under"],
                        ["before"] = (string?)w["was"] is { Length: > 0 } was ? new JsonArray((JsonNode)was) : new JsonArray(), ["after"] = (string?)w["words"] is { } now ? new JsonArray((JsonNode)now) : new JsonArray(),
                        ["from"] = new JsonArray((JsonNode)new JsonObject { ["by"] = (string?)w["by"], ["on"] = (string?)w["on"], ["drafted"] = false }),
                    });
                // Words about code no section covers have their own step (a section to pick).
                foreach (var l in will["listed"]!.AsArray().OfType<JsonObject>().Where(l => (bool?)l["undocumented"] != true))
                    notGoingIn.Add((JsonNode)new JsonObject { ["quote"] = (string?)l["quote"] ?? (string?)l["entry"], ["why"] = (string?)l["why"] });
            }
            return new JsonObject
            {
                ["ok"] = check["ok"]!.DeepClone(), ["status"] = check["status"]!.DeepClone(),
                ["changes"] = check["changes"]!.DeepClone(), ["refused"] = check["refused"]!.DeepClone(), ["warnings"] = check["warnings"]!.DeepClone(),
                ["sentences"] = sentences, ["notGoingIn"] = notGoingIn,
            };
        }
    }

    /// <summary>Save (D705 (3)): <c>fsd check</c> again, then one commit under the git name set on this machine, holding only
    /// the FSD's rulings, chapters and ids (and the trace file when the check moved its entries). D760: the sentences the PM gave,
    /// and the ones they want out, go into the chapters in that same commit; if anything fails after that, the files are put back
    /// as they were. <paramref name="mapId"/>: the map the page showed; refused when the answers changed since. Never a push.</summary>
    public JsonObject Save(string doc, string? mapId = null)
    {
        lock (gate)
        {
            EnsureIdle(doc);
            var root = repoRoot;
            var user = Git(root, ["config", "user.name"])?.Trim();
            if (string.IsNullOrEmpty(user))
                throw new StangentException("no_git_name", "Git doesn't know your name on this computer, so a save couldn't say who answered. Run `git config --global user.name \"Your Name\"` (and user.email), then save again.", ExitCodes.Failed);
            if (mapId is { Length: > 0 } && mapId.Trim() != PmAnswers.MapId(TruthMapJson(doc)))
                throw new StangentException("map_rebuilt", "The answers changed since this page showed them: reload it, look again, then save. Nothing was saved.", ExitCodes.Failed);
            var repo = Repo();
            var check = Checked(repo, doc);
            var before = Snapshot(root, doc);
            JsonObject saved;
            try
            {
                // The map isn't rebuilt yet, so the answers are counted as the page showed them.
                var words = FsdWrite.Run(repo, doc, null, null, null, null).Result["written"]!.AsArray().Count;
                if (words > 0) check = Checked(repo, doc);
                saved = Commit(doc, user, check, words);
            }
            catch
            {
                Restore(root, doc, before);
                throw;
            }
            if ((bool)saved["saved"]!) saved["rebuilt"] = Rebuild(repo, doc);
            return saved;
        }
    }

    static JsonObject Checked(StangentRepo repo, string doc)
    {
        var check = FsdCheck.Run(repo, doc);
        return check["ok"]!.GetValue<bool>() ? check : throw new StangentException("fsd_check_refused", "The FSD's chapters can't be saved as they are; nothing was saved.", ExitCodes.Failed,
            [.. check["refused"]!.AsArray().Select(r => (string?)r!["message"] ?? "")]);
    }

    /// <summary>The rulings and chapter files as they are, to put back when a save fails half way.</summary>
    static Dictionary<string, byte[]> Snapshot(string root, string doc)
    {
        var dir = FsdChapters.Dir(FsdImport.DocDir(root, doc));
        return (Directory.Exists(dir) ? Directory.GetFiles(dir) : []).Append(Rulings.PathFor(root, doc)).Where(File.Exists).ToDictionary(f => f, File.ReadAllBytes, StringComparer.Ordinal);
    }

    static void Restore(string root, string doc, Dictionary<string, byte[]> before)
    {
        var changed = before.Where(f => !File.Exists(f.Key) || !File.ReadAllBytes(f.Key).AsSpan().SequenceEqual(f.Value)).ToList();
        if (changed.Count == 0) return;
        foreach (var (path, bytes) in changed) File.WriteAllBytes(path, bytes);
        Git(root, ["reset", "-q", "--", .. SavePaths(root, doc, existingOnly: true)]);
    }

    /// <summary>The commit itself: what it says of the save, or that there was nothing to save.</summary>
    JsonObject Commit(string doc, string user, JsonObject check, int words)
    {
        var root = repoRoot;
        var paths = SavePaths(root, doc, existingOnly: true);
        if (check["trace"]?["traceIds"]?.AsArray().Count > 0 && File.Exists(Path.Combine(root, "specs", "trace.yaml"))) paths.Add("specs/trace.yaml");
        GitOrThrow(root, ["add", "--", .. paths]);
        // Exit 0: nothing staged under these paths differs from HEAD, so there is nothing to save.
        if (Git(root, ["diff", "--cached", "--quiet", "--", .. paths]) is not null)
            return new JsonObject { ["saved"] = false, ["summary"] = "Nothing to save: the FSD's answers and words are as last saved.", ["answers"] = 0 };
        var answers = Changes(doc)["unsavedAnswers"]!.GetValue<int>();
        var what = answers switch { 0 => "The FSD's words", 1 => "1 answer and the FSD's words", _ => $"{answers} answers and the FSD's words" };
        var message = $"Rulings on {doc}, saved from the Stangent dashboard\n\n{what} shown before saving, approved by {user} (D380, D705).";
        GitOrThrow(root, ["commit", "-q", "-m", message, "--", .. paths]);
        var sha = Git(root, ["rev-parse", "HEAD"])?.Trim();
        return new JsonObject
        {
            ["saved"] = true, ["commit"] = sha is { Length: >= 7 } ? sha[..7] : sha, ["by"] = user,
            ["branch"] = Git(root, ["rev-parse", "--abbrev-ref", "HEAD"])?.Trim(), ["answers"] = answers, ["words"] = words,
            ["summary"] = $"Saved as {user}. Nothing was pushed.",
        };
    }

    // ---- test priorities and edge cases (D708) ----------------------------------------------------------------------------

    /// <summary>The Tests page's data (<see cref="TestPages.Overview"/>), with the branch and the git name a save would use.</summary>
    public JsonObject Tests()
    {
        var page = EdgeCaseTickets.Annotate(repoRoot, TestPages.Overview(repoRoot));
        var user = Git(repoRoot, ["config", "user.name"])?.Trim();
        page["user"] = string.IsNullOrEmpty(user) ? null : user;
        page["branch"] = Git(repoRoot, ["rev-parse", "--abbrev-ref", "HEAD"])?.Trim();
        return page;
    }

    /// <summary>
    /// D708 (2): one answer as <c>stangent tests answer</c> gives it (an area's or a behaviour's priority, or an edge case's
    /// on the same scale (D774) with the PM's note), against the map the page was built from, so an answer by an old number is refused.
    /// Written to <c>specs/tests/answers.yaml</c>; nothing is committed.
    /// </summary>
    public JsonObject TestAnswer(string? number, string? call, string? note, string? mapId)
    {
        if (string.IsNullOrWhiteSpace(number) || string.IsNullOrWhiteSpace(call))
            throw new StangentException("bad_answer", "Say which area, behaviour or edge case the answer is for, and the answer.", ExitCodes.Usage);
        if (string.IsNullOrWhiteSpace(mapId))
            throw new StangentException("map_needed", "The page didn't say which test map it showed: reload it, then answer again.", ExitCodes.Usage);
        lock (gate) return TestPages.Answer(repoRoot, number, call, mapId, note);
    }

    /// <summary>
    /// D708 (3), D791: one commit of <c>specs/tests/answers.yaml</c> under the git name set on this machine, as <c>/stangent:tests</c>
    /// offers. Never a push; nothing else.
    /// </summary>
    public JsonObject SaveTests()
    {
        lock (gate)
        {
            var root = repoRoot;
            var user = Git(root, ["config", "user.name"])?.Trim();
            if (string.IsNullOrEmpty(user))
                throw new StangentException("no_git_name", "Git doesn't know your name on this computer, so a save couldn't say who answered. Run `git config --global user.name \"Your Name\"` (and user.email), then save again.", ExitCodes.Failed);
            var answers = TestPages.Unsaved(root);
            if (answers == 0)
                return new JsonObject { ["saved"] = false, ["summary"] = "Nothing to save: the priorities and answers are as last saved.", ["answers"] = 0 };
            // Refuses an answer naming what the app no longer has. Pages written before D791 go, out in the same commit (-A) when git knows them.
            List<string> paths = [$"{TestPages.Folder}/{TestPages.AnswersName}",
                .. TestPages.Map(root)["removedPages"]!.AsArray().Select(p => (string)p!).Where(p => !string.IsNullOrEmpty(Git(root, ["ls-files", "--", p])))];
            GitOrThrow(root, ["add", "-A", "--", .. paths]);
            var what = answers == 1 ? "1 answer" : $"{answers} answers";
            var message = $"Test priorities, saved from the Stangent dashboard\n\n{what} on the app's tests, approved by {user} (D487, D708).";
            GitOrThrow(root, ["commit", "-q", "-m", message, "--", .. paths]);
            var sha = Git(root, ["rev-parse", "HEAD"])?.Trim();
            return new JsonObject
            {
                ["saved"] = true, ["commit"] = sha is { Length: >= 7 } ? sha[..7] : sha, ["by"] = user,
                ["branch"] = Git(root, ["rev-parse", "--abbrev-ref", "HEAD"])?.Trim(), ["answers"] = answers,
                ["summary"] = $"Saved as {user}. Nothing was pushed.",
            };
        }
    }

    /// <summary>Stopping the dashboard stops a paid draft still running (its whole process tree), so nothing spends unseen.</summary>
    // ---- tickets (D721, D722) -----------------------------------------------------------------------------------------

    /// <summary>D721: the tickets linked to <paramref name="doc"/>'s truth map, read only (<see cref="TicketLinks"/>).</summary>
    public JsonObject Tickets(string doc) => TicketLinks.Build(repoRoot, doc, TruthMapJson(doc));

    JsonObject TruthMapJson(string doc) =>
        JsonNode.Parse(File.ReadAllText(TruthMap.JsonPath(repoRoot, doc))) as JsonObject
        ?? throw new StangentException("invalid_truth_map", $"specs/fsd/{doc}/truth-map.json isn't a truth map.", ExitCodes.Failed);

    IIssueTracker Tracker(StangentRepo repo) => openTracker?.Invoke(repo)
        ?? throw new StangentException("no_tracker", "This dashboard wasn't started with a ticket tracker.", ExitCodes.Usage);

    /// <summary>D796: an edge case as a ticket in the project's tracker, under this person's sign-in, then one commit of the file that says which
    /// ticket it is. The ticket exists whatever git says, so a commit that fails is said, not thrown.</summary>
    public JsonObject CreateEdgeCaseTicket(string? key)
    {
        if (!EdgeCaseTickets.Is(key)) throw new StangentException("bad_ticket", "Say which edge case to create a ticket for.", ExitCodes.Usage);
        lock (gate)
        {
            var repo = Repo();
            var who = Git(repoRoot, ["config", "user.name"])?.Trim() is { Length: > 0 } u ? u : "someone";
            IIssueTracker? tracker = null;
            JsonObject created;
            try
            {
                tracker = Tracker(repo);
                created = EdgeCaseTickets.CreateAsync(repo, tracker, key!, who).GetAwaiter().GetResult();
            }
            catch (StangentException) { throw; }
            catch (Exception e) when (e is not OperationCanceledException) { throw TrackerFailed(tracker, e); }
            finally { tracker?.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
            return CommitCreated(created, EdgeCaseTickets.TicketsFile, $"{(string)created["ticket"]!} created for an edge case, from the Stangent dashboard\n\n{key} (D796).");
        }
    }

    JsonObject CommitCreated(JsonObject created, string file, string message)
    {
        try
        {
            GitOrThrow(repoRoot, ["add", "--", file]);
            GitOrThrow(repoRoot, ["commit", "-q", "-m", message, "--", file]);
        }
        catch (StangentException e) { created["notCommitted"] = $"{(string)created["ticket"]!} was created, but {file} wasn't committed: {e.Message}"; }
        return created;
    }

    /// <summary>D799: a saved ruling that the app must change, as a ticket in the project's tracker, once, then one commit of the file that says
    /// which ticket it is and of nothing else: answers the PM hasn't saved stay unsaved. Refused for a finding a ticket is linked to already.</summary>
    public JsonObject CreateRulingTicket(string doc, string? entry)
    {
        if (string.IsNullOrWhiteSpace(entry)) throw new StangentException("bad_ticket", "Say which ruling to create a ticket for.", ExitCodes.Usage);
        lock (gate)
        {
            var map = TruthMapJson(doc);
            var (section, found) = EntryIn(map, entry);
            if (TicketLinks.Build(repoRoot, doc, map)["tickets"]!.AsArray().OfType<JsonObject>()
                    .FirstOrDefault(t => t["entries"]!.AsArray().Any(l => (string?)l!["entry"] == entry)) is { } has)
                throw new StangentException("already_created", $"This ruling has a ticket already: {(string?)has["key"]}.", ExitCodes.Usage);
            var repo = Repo();
            var who = Git(repoRoot, ["config", "user.name"])?.Trim() is { Length: > 0 } u ? u : "someone";
            IIssueTracker? tracker = null;
            JsonObject created;
            try
            {
                tracker = Tracker(repo);
                created = RulingTickets.CreateAsync(repo, tracker, doc, entry, found, section, who).GetAwaiter().GetResult();
            }
            catch (StangentException) { throw; }
            catch (Exception e) when (e is not OperationCanceledException) { throw TrackerFailed(tracker, e); }
            finally { tracker?.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
            return CommitCreated(created, RulingTickets.FileFor(doc), $"{(string)created["ticket"]!} created for a ruling on {doc}, from the Stangent dashboard\n\n{entry} (D799).");
        }
    }

    /// <summary>An entry of the truth map by its identity, with its section (null for code no section covers).</summary>
    static (JsonObject? Section, JsonObject Entry) EntryIn(JsonObject map, string entry)
    {
        bool Is(JsonObject e) => TruthMapPage.EntryKey(e["key"] as JsonObject) == entry;
        foreach (var s in (map["sections"] as JsonArray ?? []).OfType<JsonObject>())
            if ((s["entries"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(Is) is { } e) return (s, e);
        return (null, (map["undocumented"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(Is)
            ?? throw new StangentException("not_found", "That finding isn't in the truth map any more: reload the page.", ExitCodes.NotFound));
    }

    /// <summary>A tracker call that failed for a reason of its own (no sign-in, no network), said in words.</summary>
    static StangentException TrackerFailed(IIssueTracker? tracker, Exception e) =>
        e as StangentException ?? new StangentException("tracker_failed", $"{Trackers.Name(tracker?.Source ?? "")} couldn't be reached: {e.Message}", ExitCodes.Failed);

    /// <summary>
    /// D721 (3): "Check for new comments": <c>ticket pull</c> of one ticket, as the CLI runs it, then its <c>Ruling:</c>
    /// replies read (a reply's ruling is drafted into <c>rulings.yaml</c>, uncommitted, as the pull does); free, no AI.
    /// The truth map is rebuilt when a reply was drafted, so the page shows it.
    /// </summary>
    public JsonObject PullTicket(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new StangentException("bad_ticket", "Say which ticket to pull.", ExitCodes.Usage);
        lock (gate)
        {
            if (drafts.Values.Any(d => d.State == "running")) throw Busy();
            var repo = Repo();
            Trackers.CheckProject(repo.Config.Tickets, key);
            IIssueTracker? tracker = null;
            JsonObject pulled;
            try
            {
                tracker = Tracker(repo);
                pulled = TicketPull.RunAsync(repo, tracker, key).GetAwaiter().GetResult();
            }
            catch (Exception e) when (e is not OperationCanceledException) { throw TrackerFailed(tracker, e); }
            finally { tracker?.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
            JsonObject rulings;
            try { rulings = RulingReplies.Read(repo, key, pulled); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                rulings = new JsonObject { ["state"] = "failed", ["summary"] = $"Ruling replies weren't read: {e.Message}" };
            }
            var result = new JsonObject { ["key"] = key, ["comments"] = pulled["comments"]?.AsArray().Count ?? 0, ["rulings"] = rulings };
            if ((string?)rulings["state"] == "drafted" && (string?)rulings["drafted"]?["doc"] is { } doc) result["rebuilt"] = Rebuild(repo, doc);
            return result;
        }
    }

    /// <summary>The ruling's words for the ticket (D722): the same words the page shows, never a code name.</summary>
    public static string? RulingSaid(JsonObject e) => (string?)e["standing"] switch
    {
        // D760: written into the FSD in the commit that saved it: what was ruled, and what the FSD says now.
        "confirmed" when e["writtenFrom"] is JsonObject w && (bool?)w["linked"] != true => ((string?)w["ruling"] switch
        {
            "code-right" => "the app is right",
            "keep" => "keep it",
            _ => "the rule in the PM's words",
        }) + $"; the FSD now says “{(string?)e["key"]?["quote"]}”",
        "ruled" when (bool?)e["writtenFrom"]?["removed"] == true => "the app is right; the sentence was taken out of the FSD",
        "confirmed" => "yes, the app does what the FSD says",
        "not-a-match" => "no, this isn't what the FSD's sentence describes",
        _ => (string?)e["ruling"] switch
        {
            "code-right" => "the app is right" + ((string?)e["statement"] is { } w ? $"; the FSD will say “{w}”" : ""),
            "fsd-right" => "the FSD is right; the app changes to match it",
            "restated" => $"the rule is “{(string?)e["statement"]}”",
            "keep" => "keep it" + ((string?)e["statement"] is { } k ? $"; the FSD will say “{k}”" : ""),
            "remove" => "take it out of the app",
            _ => null,
        },
    };

    /// <summary>
    /// D722: "Post to KEY": once the PM's ruling on an entry a ticket asked about is saved (committed), one comment tells the
    /// ticket, under the PM's own tracker login, through the tracker's own posting (as <c>ticket post</c> posts). Refused while
    /// the ruling isn't saved, for a ticket not linked to the entry, and a second time (who posted it and when).
    /// </summary>
    public JsonObject PostRuling(string doc, string? key, string? entry)
    {
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(entry))
            throw new StangentException("bad_ticket", "Say which ticket and which ruling to post.", ExitCodes.Usage);
        lock (gate)
        {
            var map = TruthMapJson(doc);
            var linked = TicketLinks.Build(repoRoot, doc, map)["tickets"]!.AsArray().OfType<JsonObject>().FirstOrDefault(t => (string?)t["key"] == key);
            if (linked is null || !linked["entries"]!.AsArray().OfType<JsonObject>().Any(l => (string?)l["entry"] == entry))
                throw new StangentException("not_linked", $"{key} isn't linked to that finding.", ExitCodes.Usage);
            var (section, found) = EntryIn(map, entry);
            if ((bool?)found["notInScope"] == true)
                throw new StangentException("not_in_scope", "That finding is on a page the FSD leaves out: there is no ruling to post.", ExitCodes.Usage);
            if (TruthMapPage.IsWaiting(found) || RulingSaid(found) is not { } said)
                throw new StangentException("not_ruled", "There is no ruling on this finding to post yet.", ExitCodes.Usage);
            // The map says committed; an answer changed since and not saved (rulings.yaml differs from the last commit) would
            // post words nobody saved.
            if ((bool?)found["committed"] != true || Git(repoRoot, ["status", "--porcelain", "--", Rulings.PathFor(repoRoot, doc)]) is not "")
                throw new StangentException("not_saved", "Save the ruling first: only a saved ruling is posted to the ticket.", ExitCodes.Usage);
            var repo = Repo();
            var who = Git(repoRoot, ["config", "user.name"])?.Trim() is { Length: > 0 } u ? u : (string?)found["by"] ?? "the PM";
            var where = section is null ? "code no section covers" : $"{(string?)section["section"]} {(string?)section["title"]}".Trim();
            // D760: posted before its sentence went into the FSD, the record names the old one: still never posted twice.
            if (linked["posted"]!.AsArray().OfType<JsonObject>().FirstOrDefault(p => (string?)p["entry"] == entry) is { } done && found["writtenFrom"] is JsonObject)
                throw new StangentException("already_posted", $"This ruling was posted to {key} already, by {(string?)done["by"]} on {(string?)done["at"]}.", ExitCodes.Usage);
            // The sentence the ticket asked about, which the ruling may have replaced since.
            var text = RulingPosts.Text(said, (string?)found["by"], (string?)found["on"], where, (string?)found["writtenFrom"]?["quote"] ?? (string?)found["key"]?["quote"]);
            IIssueTracker? tracker = null;
            try
            {
                tracker = Tracker(repo);
                return RulingPosts.PostAsync(repo, tracker, key, entry, text, who, TimeProvider.System).GetAwaiter().GetResult();
            }
            catch (StangentException) { throw; }
            catch (Exception e) when (e is not OperationCanceledException) { throw TrackerFailed(tracker, e); }
            finally { tracker?.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
        }
    }

    public void Dispose()
    {
        lock (gate)
            foreach (var job in drafts.Values.Where(j => j.State == "running"))
                try { job.Process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
    }

    /// <summary>The files a save may commit, relative to the repo.</summary>
    static List<string> SavePaths(string root, string doc, bool existingOnly)
    {
        var rel = $"specs/fsd/{doc}";
        var all = new List<string> { $"{rel}/rulings.yaml", $"{rel}/chapters", $"{rel}/ids.json" };
        return existingOnly ? [.. all.Where(p => File.Exists(Path.Combine(root, p)) || Directory.Exists(Path.Combine(root, p)))] : all;
    }

    /// <summary>Each changed run of lines in the chapter files against HEAD: the lines before and after, and the heading above.</summary>
    public static JsonArray Sentences(string root, string doc)
    {
        var rel = $"specs/fsd/{doc}/chapters";
        var result = new JsonArray();
        // Untracked chapter files count whole: git diff doesn't show them.
        var untracked = (Git(root, ["ls-files", "--others", "--exclude-standard", "--", rel]) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var diff = Git(root, ["diff", "HEAD", "--no-color", "--no-ext-diff", "-U0", "--", rel]) ?? "";
        string? file = null;
        List<string>? newLines = null;
        JsonObject? hunk = null;
        foreach (var line in diff.Split('\n'))
        {
            if (line.StartsWith("+++ ", StringComparison.Ordinal))
            {
                file = line.StartsWith("+++ b/", StringComparison.Ordinal) ? line[6..] : null;
                newLines = file is not null && File.Exists(Path.Combine(root, file)) ? [.. File.ReadAllLines(Path.Combine(root, file))] : null;
                continue;
            }
            if (line.StartsWith("@@", StringComparison.Ordinal))
            {
                Flush();
                var plus = line.Split(' ').FirstOrDefault(p => p.StartsWith('+'));
                var start = plus is null ? 0 : int.TryParse(plus[1..].Split(',')[0], out var s) ? s : 0;
                hunk = new JsonObject { ["file"] = file, ["under"] = HeadingAbove(newLines, start), ["before"] = new JsonArray(), ["after"] = new JsonArray() };
                continue;
            }
            if (hunk is null || line.StartsWith("--- ", StringComparison.Ordinal)) continue;
            if (line.StartsWith('-') && line.Length > 1 && line[1..].Trim().Length > 0) hunk["before"]!.AsArray().Add((JsonNode)Plain(line[1..]));
            else if (line.StartsWith('+') && line.Length > 1 && line[1..].Trim().Length > 0) hunk["after"]!.AsArray().Add((JsonNode)Plain(line[1..]));
        }
        Flush();
        foreach (var f in untracked)
            result.Add((JsonNode)new JsonObject
            {
                ["file"] = f, ["under"] = null, ["before"] = new JsonArray(),
                ["after"] = new JsonArray([.. File.ReadAllLines(Path.Combine(root, f)).Where(l => l.Trim().Length > 0).Select(l => (JsonNode)Plain(l))]),
            });
        return result;

        void Flush()
        {
            if (hunk is not null && (hunk["before"]!.AsArray().Count > 0 || hunk["after"]!.AsArray().Count > 0)) result.Add((JsonNode)hunk);
            hunk = null;
        }
    }

    /// <summary>
    /// Each changed sentence with the ruling it came from (<c>writtenFrom</c>): who ruled and when when that ruling was
    /// saved, else null (an answer not saved yet), and whether an AI drafted the words (a ruling that the app is right).
    /// </summary>
    static JsonArray From(string root, string doc, JsonArray sentences)
    {
        var (file, _) = Rulings.Load(root, doc);
        var written = file?.All.Where(e => e.WrittenFrom is { } w && (bool?)w["linked"] != true && e.KeyQuote is not null).ToList() ?? [];
        foreach (var s in sentences.OfType<JsonObject>())
        {
            var after = string.Join("\n", s["after"]!.AsArray().Select(a => (string?)a));
            s["from"] = new JsonArray([.. written.Where(e => after.Contains(e.KeyQuote!, StringComparison.Ordinal)).Select(e => (JsonNode)new JsonObject
            {
                ["by"] = (string?)e.WrittenFrom!["by"], ["on"] = (string?)e.WrittenFrom["on"],
                ["drafted"] = (string?)e.WrittenFrom["ruling"] == "code-right" && e.WrittenFrom["statement"] is null,
            })]);
        }
        return sentences;
    }

    /// <summary>A heading line without its permanent-id marker ("## 7.2 Reading list details &lt;!-- S-0019 --&gt;" → "7.2 Reading list details").</summary>
    static string Plain(string line)
    {
        var t = line.Trim();
        var marker = t.IndexOf("<!--", StringComparison.Ordinal);
        if (marker >= 0 && t.EndsWith("-->", StringComparison.Ordinal)) t = t[..marker].TrimEnd();
        return t.TrimStart('#').Trim() is var h && t.StartsWith('#') ? h : t;
    }

    static string? HeadingAbove(List<string>? lines, int start)
    {
        if (lines is null) return null;
        for (var i = Math.Min(start, lines.Count) - 1; i >= 0; i--)
            if (lines[i].StartsWith('#')) return Plain(lines[i]);
        return null;
    }

    // ---- git ----------------------------------------------------------------------------------------------------------

    /// <summary>git's output, or null when it exits with anything but 0.</summary>
    static string? Git(string root, IEnumerable<string> args)
    {
        var (code, output, _) = RunGit(root, args);
        return code == 0 ? output : null;
    }

    static void GitOrThrow(string root, IEnumerable<string> args)
    {
        var (code, _, error) = RunGit(root, args);
        if (code != 0) throw new StangentException("git_failed", $"git couldn't save: {error.Trim()}", ExitCodes.Failed);
    }

    static (int Code, string Output, string Error) RunGit(string root, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEndAsync();
            var error = p.StandardError.ReadToEnd();
            p.WaitForExit();
            return (p.ExitCode, output.Result, error);
        }
        catch (System.ComponentModel.Win32Exception e) { return (-1, "", e.Message); }
    }
}
