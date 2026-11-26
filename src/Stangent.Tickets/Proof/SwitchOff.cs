using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Flows;
using Stangent.Graph;

namespace Stangent.Tickets.Proof;

/// <summary>
/// D492, D497, D498, Phase 5 layer 2: <c>stangent tests check</c>. For each exit a test class runs (layer 1), the exit is
/// switched off in a scratch worktree and the class run: it <b>checks</b> the exit when it passes as is and fails switched
/// off, and only <b>runs</b> it when it still passes. Free, no AI; one build per exit, two runs per class.
/// </summary>
public static partial class SwitchOff
{
    public sealed record Options(int Jobs, string? Only = null, int? Max = null);

    /// <summary>One exit to switch off, with the classes to run against it.</summary>
    internal sealed record Target(string ExitFile, int ExitLine, string Kind, string What, Condition Condition, List<string> Classes);

    public const string Wrapper = "global::System.InvalidProgramException";
    public const string Never = "!object.ReferenceEquals(null, null)";

    /// <summary>Verdicts a later run may take as they are (the rest are retried).</summary>
    static readonly HashSet<string> Settled = [CheckVerdict.Checks, CheckVerdict.RunsOnly, CheckVerdict.CantSwitchOff];

    /// <summary>
    /// The file's text with the exit switched off, or why it can't be. D498: a <c>throw</c> exit's value is wrapped in another
    /// type (forcing a condition can reroute into the same error elsewhere: Sonarr's <c>EpisodeService.cs:264</c>). Any other
    /// exit's <c>if</c> condition is wrapped never to fire, only when the exit is all that condition guards (a one-line
    /// <c>if (x) return y;</c>, or the exit alone in its block): switching a condition that guards more would make a test fail
    /// for the other code (fresh check). <c>else</c>/<c>unless</c> exits are reached past another branch, so switching that
    /// branch changes more than the exit: not switched.
    /// </summary>
    public static (string? Text, string? Why) Switched(string text, string kind, int exitLine, Condition condition, string what = "")
    {
        var (edited, why) = Edit(text, kind, exitLine, condition, what);
        return (edited is null ? null : NoWarnings(edited), why);
    }

    /// <summary>Every warning off in the switched file: repos build style rules as errors (Sonarr's SA1119 on the added
    /// parentheses), which would make a switch "not compile" for its looks.</summary>
    static string NoWarnings(string text) => text.StartsWith('\uFEFF') ? "\uFEFF#pragma warning disable\n" + text[1..] : "#pragma warning disable\n" + text;

    static (string? Text, string? Why) Edit(string text, string kind, int exitLine, Condition condition, string what)
    {
        var lines = text.Split('\n');
        if (kind == "throw")
        {
            if (exitLine < 1 || exitLine > lines.Length) return (null, "its line isn't in the file");
            var (col, why) = ThrowAt(lines[exitLine - 1], what);
            if (col < 0) return (null, why);
            var from = lines.Take(exitLine - 1).Sum(l => l.Length + 1) + col;
            var end = ValueEnd(text, from);
            if (end < 0) return (null, "the thrown value's end couldn't be found");
            var value = text[from..end].TrimEnd();
            return (text[..from] + $"new {Wrapper}(\"stangent: switched off\", {value})" + text[(from + value.Length)..], null);
        }
        if (condition.Kind != "if")
            return (null, condition.Kind is "else" or "unless"
                ? "it's reached past another branch, and switching that branch changes more than the exit"
                : $"its condition is a `{condition.Kind}`, which can't be switched off by rewriting it");
        if (condition.Line < 1 || condition.Line > lines.Length || exitLine < 1 || exitLine > lines.Length) return (null, "its condition's line isn't in the file");
        if (!GuardsOnly(lines, condition.Line, exitLine)) return (null, "its condition guards more than the exit");
        if (DeclaresRx().IsMatch(condition.Code)) return (null, "its condition declares a variable the code after it uses");
        var (line, w) = Switch(lines[condition.Line - 1], condition);
        if (line is null) return (null, w);
        lines[condition.Line - 1] = line;
        return (string.Join('\n', lines), null);
    }

    /// <summary>The condition's line with its code wrapped never to fire; null (with why) when it isn't written once there.</summary>
    public static (string? Line, string? Why) Switch(string line, Condition c)
    {
        if (c.Kind != "if") return (null, $"its condition is a `{c.Kind}`, which isn't switched off by rewriting it");
        var at = line.IndexOf(c.Code, StringComparison.Ordinal);
        if (at < 0 || line.IndexOf(c.Code, at + 1, StringComparison.Ordinal) >= 0) return (null, "its condition isn't written once on its own line");
        return (line[..at] + $"{Never} && ({c.Code})" + line[(at + c.Code.Length)..], null);
    }

    /// <summary>Whether the <c>if</c> on <paramref name="cond"/> guards the exit on <paramref name="exit"/> and nothing else.</summary>
    internal static bool GuardsOnly(string[] lines, int cond, int exit)
    {
        string L(int n) => n >= 1 && n <= lines.Length ? lines[n - 1].Trim() : "";
        if (cond == exit) return !L(cond).EndsWith('{');                                              // if (x) return y;
        if (exit == cond + 1) return !L(cond).EndsWith('{') ? !L(exit).EndsWith('{') : L(exit + 1).StartsWith('}'); // braceless, or alone in { }
        return exit == cond + 2 && L(cond + 1) == "{" && L(exit + 1).StartsWith('}');               // brace on its own line
    }

    /// <summary>Where the thrown value starts on the exit's line: outside strings and comments, the one throw there, or the
    /// one throwing the exit's own type when there are several; -1 with why otherwise.</summary>
    internal static (int Column, string? Why) ThrowAt(string line, string what)
    {
        var found = new List<int>();
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '/' && i + 1 < line.Length && line[i + 1] == '/') break;
            if (ch is '"' or '\'')
            {
                for (i++; i < line.Length && line[i] != ch; i++) if (line[i] == '\\') i++;
                continue;
            }
            if (string.CompareOrdinal(line, i, "throw", 0, 5) == 0 && (i == 0 || !char.IsLetterOrDigit(line[i - 1]) && line[i - 1] != '_')
                && i + 5 < line.Length && char.IsWhiteSpace(line[i + 5]))
            {
                var v = i + 5;
                while (v < line.Length && char.IsWhiteSpace(line[v])) v++;
                if (v < line.Length && line[v] != ';') found.Add(v);
            }
        }
        if (found.Count == 0) return (-1, "no `throw` with a value on its line (a bare rethrow, or written elsewhere)");
        if (found.Count == 1) return (found[0], null);
        var type = ThrowsRx().Match(what) is { Success: true } m ? m.Groups[1].Value : null;
        var mine = type is null ? [] : found.Where(v => Regex.IsMatch(line[v..], $@"^new\s+(?:[\w.]+\.)?{Regex.Escape(type)}\b")).ToList();
        return mine.Count == 1 ? (mine[0], null) : (-1, "several `throw`s on its line, and which is this exit's can't be told");
    }

    /// <summary>Where an expression starting at <paramref name="from"/> ends: the first <c>;</c>, <c>,</c> or <c>:</c>, or an
    /// unmatched closing bracket, outside brackets, generic argument lists and literals; -1 when none.</summary>
    internal static int ValueEnd(string text, int from)
    {
        var depth = 0;
        for (var i = from; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch is '"' or '\'')
            {
                var verbatim = ch == '"' && i > 0 && (text[i - 1] == '@' || (i > 1 && text[i - 1] == '$' && text[i - 2] == '@'));
                for (i++; i < text.Length; i++)
                {
                    if (!verbatim && text[i] == '\\') { i++; continue; }
                    if (text[i] == ch) { if (verbatim && i + 1 < text.Length && text[i + 1] == '"') { i++; continue; } break; }
                }
                continue;
            }
            // A generic argument list right after a name (`X<A, B>`): skipped whole, so its commas don't end the value.
            if (ch == '<' && i > from && (char.IsLetterOrDigit(text[i - 1]) || text[i - 1] == '_') && GenericEnd(text, i) is var g and > 0) { i = g; continue; }
            if (ch is '(' or '[' or '{') depth++;
            else if (ch is ')' or ']' or '}') { if (depth == 0) return i; depth--; }
            else if (depth == 0 && ch is ';' or ',' or ':') return i;
        }
        return -1;
    }

    /// <summary>The matching <c>&gt;</c> of a generic argument list opening at <paramref name="open"/>; -1 when it isn't one.</summary>
    static int GenericEnd(string text, int open)
    {
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '<') depth++;
            else if (ch == '>') { if (--depth == 0) return i; }
            else if (!(char.IsLetterOrDigit(ch) || ch is '_' or '.' or ',' or ' ' or '?' or '[' or ']')) return -1;
        }
        return -1;
    }

    public static JsonObject Run(StangentRepo repo, CodeGraph graph, Options options, Action<string>? progress = null)
    {
        var started = Stopwatch.StartNew();
        var root = repo.Root;
        var coverage = TestCoverage.Load(root) ?? throw new StangentException("usage", "No .stangent/coverage.json: run `stangent tests coverage` first (D495).");
        var set = FlowBuilder.Build(graph, root);
        var nodes = graph.AllNodes.DistinctBy(n => n.Id).ToDictionary(n => n.Id, StringComparer.Ordinal);
        var runner = CoverageRun.Classes(graph, root, nodes).GroupBy(c => c.Class, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var classFiles = TestCases.Find(graph, root).Where(id => TestCases.ClassOf(id) is not null)
            .GroupBy(id => TestCases.ClassOf(id)!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(id => nodes[id].File!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
        var ranFiles = coverage.Classes.ToDictionary(c => c.Id, c => c.Lines.Keys.Order(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
        var failing = coverage.Classes.Where(c => c.Failed > 0).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var previous = TestChecks.Load(root) ?? new TestChecks();
        var reuse = previous.Items.GroupBy(v => (v.File, v.Line, v.Class)).ToDictionary(g => g.Key, g => g.First());

        // Every exit place a class runs, once (its first condition), across the whole app; the scope picks from it.
        var targets = new Dictionary<(string, int), Target>();
        foreach (var f in set.Flows)
            foreach (var sc in f.Scenarios)
            {
                if (sc.Exit is not int x || x < 1 || x > f.Exits.Count || sc.TestedBy.Count == 0) continue;
                var exit = f.Exits[x - 1];
                var key = (exit.At.File, exit.At.Line);
                if (!targets.TryGetValue(key, out var t))
                    targets[key] = t = new Target(exit.At.File, exit.At.Line, exit.Kind, exit.What, exit.Conditions.FirstOrDefault() ?? new Condition("none", "", exit.At.File, exit.At.Line), []);
                foreach (var cls in sc.TestedBy) if (!t.Classes.Contains(cls)) t.Classes.Add(cls);
            }
        var places = targets.Keys.ToHashSet();
        var ordered = targets.Values.Where(t => options.Only is not { } only || t.ExitFile.Contains(only, StringComparison.Ordinal))
            .OrderBy(t => t.ExitFile, StringComparer.Ordinal).ThenBy(t => t.ExitLine).ToList();
        if (options.Max is int max) ordered = [.. ordered.Take(max)];

        // A verdict's fingerprint: the exit's file, the class's own files and every file its coverage run went through.
        string Fingerprint(string exitHash, string cls) => exitHash + ":" + string.Join(",",
            (classFiles.GetValueOrDefault(cls) ?? []).Concat(ranFiles.GetValueOrDefault(cls) ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(f => Hash(root, f)));
        CheckVerdict Verdict(Target t, string cls, string verdict, string? why) =>
            new(t.ExitFile, t.ExitLine, cls, verdict, why, AssertNames(root, classFiles.GetValueOrDefault(cls) ?? [], t.What), Hash(root, t.ExitFile), Fingerprint(Hash(root, t.ExitFile), cls));

        // D500: error types the app's own code catches (by simple name), with each thrown type's base types, so a throw whose
        // error is caught in the app isn't wrapped: the wrapper would escape that catch and change more than the exit.
        var caught = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in nodes.Values.Where(n => !n.IsTest && n.File is { } f && f.EndsWith(".cs", StringComparison.Ordinal)).Select(n => n.File!).Distinct(StringComparer.Ordinal))
        {
            var path = Path.Combine(root, file);
            if (!File.Exists(path)) continue;
            foreach (Match m in CatchRx().Matches(File.ReadAllText(path))) caught.Add(m.Groups[1].Value.Split('.')[^1]);
        }
        var typesByName = nodes.Values.Where(n => n.Kind == NodeKind.Type).ToLookup(n => n.Id[(n.Id.LastIndexOf('.') + 1)..].Split('`')[0], StringComparer.Ordinal);
        var bases = graph.AllEdges.Where(e => e.Kind == EdgeKind.Inherits).ToLookup(e => e.Source, e => e.Target, StringComparer.Ordinal);
        bool CaughtInApp(string what)
        {
            if (ThrowsRx().Match(what) is not { Success: true } m) return false;
            var names = new HashSet<string>(StringComparer.Ordinal) { m.Groups[1].Value };
            var queue = new Queue<string>(typesByName[m.Groups[1].Value].Select(n => n.Id));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (queue.TryDequeue(out var id))
                foreach (var b in bases[id])
                    if (seen.Add(b)) { names.Add(b[(b.LastIndexOf('.') + 1)..].Split('`')[0]); queue.Enqueue(b); }
            names.Remove("Exception");
            names.Remove("SystemException");
            return names.Overlaps(caught);
        }

        var verdicts = new ConcurrentBag<CheckVerdict>();
        var todo = new List<(Target Target, List<string> Classes, string File, string Text)>();
        foreach (var t in ordered)
        {
            var fresh = new List<string>();
            foreach (var cls in t.Classes.Order(StringComparer.Ordinal))
            {
                if (reuse.TryGetValue((t.ExitFile, t.ExitLine, cls), out var old) && Settled.Contains(old.Verdict) && old.Fingerprint == Fingerprint(Hash(root, t.ExitFile), cls)) { verdicts.Add(old); continue; }
                if (failing.Contains(cls)) { verdicts.Add(Verdict(t, cls, CheckVerdict.FailsToday, "a test in the class failed in the coverage run")); continue; }
                if (!runner.ContainsKey(cls)) { verdicts.Add(Verdict(t, cls, CheckVerdict.NotRun, "the class isn't in the graph's test cases")); continue; }
                fresh.Add(cls);
            }
            if (fresh.Count == 0) continue;
            var wrap = t.Kind == "throw" && !CaughtInApp(t.What);
            var kind = wrap ? "throw" : t.Kind == "throw" ? "throw-caught" : t.Kind;
            var edited = wrap ? t.ExitFile : t.Condition.File;
            var (switched, why) = File.Exists(Path.Combine(root, edited)) ? Switched(File.ReadAllText(Path.Combine(root, edited)), kind, t.ExitLine, t.Condition, t.What) : (null, "its file is gone");
            if (switched is null && kind == "throw-caught") why = "its error is caught elsewhere in the app, so it isn't wrapped, and " + why;
            if (switched is null) { foreach (var cls in fresh) verdicts.Add(Verdict(t, cls, CheckVerdict.CantSwitchOff, why)); continue; }
            todo.Add((t, fresh, edited, switched));
        }

        var args = TestTargets.DotnetArgs(repo);
        var filter = repo.Config.Tickets.TestFilter;
        var (_, topText) = Exec(root, "git rev-parse --show-toplevel", TimeSpan.FromMinutes(1));
        var (_, prefixText) = Exec(root, "git rev-parse --show-prefix", TimeSpan.FromMinutes(1));
        var top = topText.Trim();
        var prefix = prefixText.Trim();
        // A folder of its own per run, so two runs never remove each other's worktrees.
        var work = Path.Combine(root, ".stangent", "switch-off", $"run-{Environment.ProcessId}-{DateTime.UtcNow.Ticks}");
        var jobs = Math.Max(1, Math.Min(options.Jobs, Math.Max(1, todo.Count)));
        var created = new ConcurrentBag<string>();
        var slots = new BlockingCollection<string>();
        var builds = new ConcurrentDictionary<(string, string), string?>();
        var baselines = new ConcurrentDictionary<(string, string), (string Verdict, string Why)?>();
        try
        {
            for (var k = 0; k < jobs && todo.Count > 0; k++)
            {
                var path = Path.Combine(work, $"slot{k}");
                created.Add(path);
                slots.Add(Path.Combine(Scratch(top, path), prefix));
            }
            var done = 0;
            Parallel.ForEach(todo, new ParallelOptions { MaxDegreeOfParallelism = jobs }, item =>
            {
                var slot = slots.Take();
                try
                {
                    foreach (var v in Check(slot, item.Target, item.Classes, item.File, item.Text)) verdicts.Add(v);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException)
                {
                    foreach (var cls in item.Classes) verdicts.Add(Verdict(item.Target, cls, CheckVerdict.NotRun, "the check failed: " + e.Message));
                }
                finally { slots.Add(slot); }
                progress?.Invoke($"[{Interlocked.Increment(ref done)}/{todo.Count}] {item.Target.ExitFile}:{item.Target.ExitLine}");
            });
        }
        finally
        {
            foreach (var path in created) Exec(top, $"git worktree remove --force {Quote(path)}", TimeSpan.FromMinutes(2));
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            Exec(top, "git worktree prune", TimeSpan.FromMinutes(1));
        }

        // One verdict per place and class. A scoped run keeps the earlier verdicts it didn't revisit, for places still there.
        var result = new TestChecks();
        var mine = verdicts.GroupBy(v => (v.File, v.Line, v.Class)).Select(g => g.OrderBy(v => v.Verdict, StringComparer.Ordinal).First()).ToList();
        var seen = mine.Select(v => (v.File, v.Line, v.Class)).ToHashSet();
        result.Items.AddRange(mine);
        if (options.Only is not null || options.Max is not null)
            result.Items.AddRange(previous.Items.Where(v => !seen.Contains((v.File, v.Line, v.Class)) && places.Contains((v.File, v.Line))));
        result.Save(root);
        return new JsonObject
        {
            ["file"] = TestChecks.RelativePath, ["exits"] = ordered.Count, ["pairs"] = mine.Count,
            ["byVerdict"] = new JsonObject([.. mine.GroupBy(v => v.Verdict).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => KeyValuePair.Create(g.Key, (JsonNode?)g.Count()))]),
            ["assertNamesError"] = mine.Count(v => v.AssertNamesError), ["jobs"] = jobs, ["seconds"] = Math.Round(started.Elapsed.TotalSeconds),
        };

        IEnumerable<CheckVerdict> Check(string slot, Target t, List<string> classes, string file, string switchedText)
        {
            var path = Path.Combine(slot, file);
            var original = File.ReadAllText(path);
            var output = new List<CheckVerdict>();
            foreach (var project in classes.Select(c => runner[c].Project).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                var mineHere = classes.Where(c => runner[c].Project == project).ToList();
                // As it is first: the project builds in this slot, and each class passes, before anything is switched.
                var build = builds.GetOrAdd((slot, project), _ => Build(slot, project));
                if (build is not null) { output.AddRange(mineHere.Select(c => Verdict(t, c, CheckVerdict.NotRun, "the scratch worktree doesn't build as it is: " + build))); continue; }
                var ready = new List<string>();
                foreach (var cls in mineHere)
                {
                    var b = baselines.GetOrAdd((slot, cls), _ => RunClass(slot, project, cls) switch
                    {
                        ("fail", var why) => (CheckVerdict.FailsToday, "a test in the class fails before anything is switched: " + why),
                        ("none", var why) => (CheckVerdict.NotRun, why),
                        _ => null,
                    });
                    if (b is { } bad) output.Add(Verdict(t, cls, bad.Verdict, bad.Why));
                    else ready.Add(cls);
                }
                if (ready.Count == 0) continue;
                try
                {
                    File.WriteAllText(path, switchedText);
                    var (code, log) = Exec(slot, $"dotnet build {Quote(project)} {args} -nologo -v q", TimeSpan.FromMinutes(20));
                    if (code == -1) { output.AddRange(ready.Select(c => Verdict(t, c, CheckVerdict.NotRun, "the switched build timed out"))); continue; }
                    if (code != 0) { output.AddRange(ready.Select(c => Verdict(t, c, CheckVerdict.DoesntCompile, "switched off, the code doesn't compile: " + LastLines(log, 2)))); continue; }
                    foreach (var cls in ready)
                        output.Add(RunClass(slot, project, cls) switch
                        {
                            ("fail", _) => Verdict(t, cls, CheckVerdict.Checks, null),
                            ("pass", _) => Verdict(t, cls, CheckVerdict.RunsOnly, null),
                            (_, var why) => Verdict(t, cls, CheckVerdict.NotRun, why),
                        });
                }
                finally
                {
                    File.WriteAllText(path, original);
                    // Back as it was, so the next exit in this slot builds from the unswitched code.
                    Exec(slot, $"dotnet build {Quote(project)} {args} -nologo -v q", TimeSpan.FromMinutes(20));
                }
            }
            return output;
        }

        string? Build(string slot, string project)
        {
            var (code, log) = Exec(slot, $"dotnet build {Quote(project)} {args} -nologo -v q", TimeSpan.FromMinutes(30));
            return code == 0 ? null : code == -1 ? "timed out" : LastLines(log, 2);
        }

        // "pass", "fail" or "none" (nothing ran: no match, a crash, a timeout), with why.
        (string Outcome, string Why) RunClass(string slot, string project, string cls)
        {
            var only = $"FullyQualifiedName~{runner[cls].Filter}";
            var f = filter is { Length: > 0 } ? $"({only})&({filter})" : only;
            var (code, run) = Exec(slot, $"dotnet test {Quote(project)} {Properties(args)} --no-build --filter {Quote(f)}", TimeSpan.FromMinutes(10));
            if (code == -1) return ("none", "the test run timed out");
            if (run.Contains("Test Run Aborted", StringComparison.Ordinal) || run.Contains("host process crashed", StringComparison.OrdinalIgnoreCase)) return ("none", "the test host crashed");
            var failed = Count(FailedRx(), run);
            var passed = Count(PassedRx(), run);
            return failed > 0 ? ("fail", LastLines(run, 1)) : passed > 0 ? ("pass", "") : ("none", "no test ran: " + LastLines(run, 2));
        }
    }

    /// <summary>Whether one of the class's test files has an assert line naming the exit's error type ("throws X").</summary>
    internal static bool AssertNames(string root, IReadOnlyList<string> files, string what)
    {
        var m = ThrowsRx().Match(what);
        if (!m.Success) return false;
        var type = m.Groups[1].Value;
        foreach (var file in files)
        {
            var path = Path.Combine(root, file);
            if (!File.Exists(path)) continue;
            foreach (var line in File.ReadLines(path))
                if (line.Contains(type, StringComparison.Ordinal) && AssertRx().IsMatch(line)) return true;
        }
        return false;
    }

    /// <summary>A scratch worktree of the repository at <paramref name="top"/>, at HEAD, with the checkout's changes in: tracked
    /// files it changed (a pinned global.json too) copied, ones it deleted or renamed away removed, and its untracked code and
    /// build files copied; never Stangent's own output.</summary>
    static string Scratch(string top, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var (code, log) = Exec(top, $"git worktree add --detach {Quote(path)} HEAD", TimeSpan.FromMinutes(5));
        if (code != 0) throw new StangentException("git", "Couldn't make a scratch worktree: " + LastLines(log, 2));
        var (_, tracked) = Exec(top, "git diff --name-only HEAD", TimeSpan.FromMinutes(2));
        var (_, untracked) = Exec(top, "git ls-files --others --exclude-standard", TimeSpan.FromMinutes(2));
        static IEnumerable<string> Lines(string s) => s.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        static bool Ours(string f) => f.StartsWith(".stangent/", StringComparison.Ordinal) || f.Contains("/.stangent/", StringComparison.Ordinal)
            || f.StartsWith("specs/", StringComparison.Ordinal) || f.Contains("/specs/", StringComparison.Ordinal);
        foreach (var file in Lines(tracked).Concat(Lines(untracked).Where(f => BuildFile().IsMatch(f))).Where(f => !Ours(f)).Distinct(StringComparer.Ordinal))
        {
            var from = Path.Combine(top, file);
            var to = Path.Combine(path, file);
            if (!File.Exists(from)) { if (File.Exists(to)) File.Delete(to); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(from, to, true);
        }
        return path;
    }

    static readonly ConcurrentDictionary<string, string> Hashes = new(StringComparer.Ordinal);

    static string Hash(string root, string file) => Hashes.GetOrAdd(Path.Combine(root, file), p => File.Exists(p) ? TestCoverage.Hash(File.ReadAllText(p)) : "");

    static (int Code, string Output) Exec(string cwd, string command, TimeSpan timeout)
    {
        var psi = new ProcessStartInfo("/bin/sh") { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true };
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add(command);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeout)) { p.Kill(entireProcessTree: true); return (-1, "timed out after " + timeout); }
        return (p.ExitCode, stdout.Result + stderr.Result);
    }

    static string Properties(string args) => string.Join(' ', Regex.Matches(args, @"'(?:[^']|'\\'')*'|\S+").Select(m => m.Value)
        .Where(a => a.TrimStart('\'').StartsWith("-p:", StringComparison.Ordinal) || a.TrimStart('\'').StartsWith("-property:", StringComparison.Ordinal)));

    static int Count(Regex rx, string output) => rx.Matches(output).Sum(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));

    static string LastLines(string output, int n) => string.Join(" ", output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(n));

    static string Quote(string s) => Regex.IsMatch(s, @"^[A-Za-z0-9_./:=@+,-]+$") ? s : "'" + s.Replace("'", "'\\''") + "'";

    [GeneratedRegex(@"Passed:\s+(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex PassedRx();

    [GeneratedRegex(@"Failed:\s+(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex FailedRx();

    [GeneratedRegex(@"\.(cs|csproj|props|targets)$|(^|/)(global\.json|nuget\.config|NuGet\.Config)$")]
    private static partial Regex BuildFile();

    // A pattern or out variable the condition declares: `x is Foo f`, `x is not Foo f`, `out var v`, `out Foo v`.
    [GeneratedRegex(@"\bis\s+(?:not\s+)?[\w.<>\[\]?]+\s+@?[A-Za-z_]\w*\b(?!\s*[.(])|\bout\s+(?:var|[\w.<>\[\]?]+)\s+@?[A-Za-z_]\w*")]
    private static partial Regex DeclaresRx();

    [GeneratedRegex(@"\bcatch\s*\(\s*([\w.]+)")]
    private static partial Regex CatchRx();

    [GeneratedRegex(@"throws (\w+)")]
    private static partial Regex ThrowsRx();

    [GeneratedRegex(@"Assert|Should|Throws|Expect|Verify", RegexOptions.IgnoreCase)]
    private static partial Regex AssertRx();
}
