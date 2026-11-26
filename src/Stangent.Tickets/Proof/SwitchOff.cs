using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Flows;
using Stangent.Graph;

namespace Stangent.Tickets.Proof;

/// <summary>
/// D492, D497, Phase 5 layer 2: <c>stangent tests check</c>. For each exit a test class runs (layer 1), the exit's condition
/// is rewritten never to fire, in a scratch worktree, and the class is run: it <b>checks</b> the exit when it now fails, and
/// only <b>runs</b> it when it still passes. Free, no AI; one build and one run per switched condition.
/// </summary>
public static partial class SwitchOff
{
    public sealed record Options(int Jobs, string? Only = null, int? Max = null);

    /// <summary>One condition to switch off, with the classes to run against it.</summary>
    internal sealed record Target(string ExitFile, int ExitLine, string Kind, string What, Condition Condition, List<string> Classes);

    public const string Wrapper = "global::System.InvalidProgramException";

    /// <summary>
    /// D498: a <c>throw</c> exit is switched off by its outcome, not its condition: what it throws is wrapped in another type, so a
    /// test that checks this error fails, while forcing a condition can reroute into the same error elsewhere (Sonarr's
    /// <c>EpisodeService.cs:264</c>: the forced <c>else if</c> reads a null <c>part.Value</c>, the same InvalidOperationException).
    /// Other exits switch their condition (<see cref="Switch"/>). Returns the file's new text, or why it can't be done.
    /// </summary>
    public static (string? Text, string? Why) Switched(string text, string kind, int exitLine, Condition condition)
    {
        var lines = text.Split('\n');
        if (kind != "throw")
        {
            if (condition.Line < 1 || condition.Line > lines.Length) return (null, "its condition's line isn't in the file");
            var (line, why) = Switch(lines[condition.Line - 1], condition);
            if (line is null) return (null, why);
            lines[condition.Line - 1] = line;
            return (string.Join('\n', lines), null);
        }
        if (exitLine < 1 || exitLine > lines.Length) return (null, "its line isn't in the file");
        var start = lines.Take(exitLine - 1).Sum(l => l.Length + 1);
        var at = ThrowRx().Match(lines[exitLine - 1]);
        if (!at.Success) return (null, "no `throw` with a value on its line (a bare rethrow, or written elsewhere)");
        var from = start + at.Index + at.Length; // the thrown value starts here
        var end = ValueEnd(text, from);
        if (end < 0) return (null, "the thrown value's end couldn't be found");
        var value = text[from..end].TrimEnd();
        return (text[..from] + $"new {Wrapper}(\"stangent: switched off\", {value})" + text[(from + value.Length)..], null);
    }

    /// <summary>Where an expression starting at <paramref name="from"/> ends: the first <c>;</c>, <c>,</c> or unmatched closing
    /// bracket outside brackets and string or character literals; -1 when none.</summary>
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
            if (ch is '(' or '[' or '{') depth++;
            else if (ch is ')' or ']' or '}') { if (depth == 0) return i; depth--; }
            else if (depth == 0 && ch is ';' or ',') return i;
        }
        return -1;
    }

    public const string Never = "!object.ReferenceEquals(null, null)", Always = "object.ReferenceEquals(null, null)";

    /// <summary>The condition's line with its code wrapped so the exit never fires; null (with why) when it can't be done.</summary>
    public static (string? Line, string? Why) Switch(string line, Condition c)
    {
        if (c.Kind is not ("if" or "else" or "unless")) return (null, $"its condition is a `{c.Kind}`, which can't be switched off by rewriting it");
        var at = line.IndexOf(c.Code, StringComparison.Ordinal);
        if (at < 0 || line.IndexOf(c.Code, at + 1, StringComparison.Ordinal) >= 0) return (null, "its condition isn't written once on its own line");
        var wrapped = c.Kind == "if" ? $"{Never} && ({c.Code})" : $"{Always} || ({c.Code})";
        return (line[..at] + wrapped + line[(at + c.Code.Length)..], null);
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
        var failing = coverage.Classes.Where(c => c.Failed > 0).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var previous = TestChecks.Load(root) ?? new TestChecks();
        var reuse = previous.Items.GroupBy(v => (v.File, v.Line, v.Class)).ToDictionary(g => g.Key, g => g.First());

        // Every exit a class runs, once, by its condition.
        var targets = new Dictionary<(string, int, string), Target>();
        foreach (var f in set.Flows)
            foreach (var sc in f.Scenarios)
            {
                if (sc.Exit is not int x || x < 1 || x > f.Exits.Count || sc.TestedBy.Count == 0) continue;
                var exit = f.Exits[x - 1];
                if (options.Only is { } only && !exit.At.File.Contains(only, StringComparison.Ordinal) && !f.Id.Contains(only, StringComparison.Ordinal)) continue;
                var cond = exit.Conditions.FirstOrDefault() ?? new Condition("none", "", exit.At.File, exit.At.Line);
                var key = (exit.At.File, exit.At.Line, cond.Code);
                if (!targets.TryGetValue(key, out var t)) targets[key] = t = new Target(exit.At.File, exit.At.Line, exit.Kind, exit.What, cond, []);
                foreach (var cls in sc.TestedBy) if (!t.Classes.Contains(cls)) t.Classes.Add(cls);
            }
        var ordered = targets.Values.OrderBy(t => t.ExitFile, StringComparer.Ordinal).ThenBy(t => t.ExitLine).ToList();
        if (options.Max is int max) ordered = [.. ordered.Take(max)];

        var verdicts = new ConcurrentBag<CheckVerdict>();
        var todo = new List<(Target Target, List<string> Classes)>();
        foreach (var t in ordered)
        {
            var exitHash = Hash(root, t.ExitFile);
            var fresh = new List<string>();
            foreach (var cls in t.Classes.Order(StringComparer.Ordinal))
            {
                var fp = exitHash + ":" + string.Join(",", (classFiles.GetValueOrDefault(cls) ?? []).Select(f => Hash(root, f)));
                var assertNames = AssertNames(root, classFiles.GetValueOrDefault(cls) ?? [], t.What);
                if (reuse.TryGetValue((t.ExitFile, t.ExitLine, cls), out var old) && old.Fingerprint == fp) { verdicts.Add(old); continue; }
                if (failing.Contains(cls)) { verdicts.Add(new CheckVerdict(t.ExitFile, t.ExitLine, cls, CheckVerdict.FailsToday, "a test in the class fails on today's code", assertNames, exitHash, fp)); continue; }
                if (!runner.ContainsKey(cls)) { verdicts.Add(new CheckVerdict(t.ExitFile, t.ExitLine, cls, CheckVerdict.NotRun, "the class isn't in the graph's test cases", assertNames, exitHash, fp)); continue; }
                fresh.Add(cls);
            }
            if (fresh.Count == 0) continue;
            var edited = t.Kind == "throw" ? t.ExitFile : t.Condition.File;
            var (switched, why) = Switched(File.ReadAllText(Path.Combine(root, edited)), t.Kind, t.ExitLine, t.Condition);
            if (switched is null)
            {
                foreach (var cls in fresh) verdicts.Add(new CheckVerdict(t.ExitFile, t.ExitLine, cls, CheckVerdict.CantSwitchOff, why, AssertNames(root, classFiles.GetValueOrDefault(cls) ?? [], t.What), exitHash, Fp(cls)));
                continue;
            }
            todo.Add((t, fresh));

            string Fp(string cls) => exitHash + ":" + string.Join(",", (classFiles.GetValueOrDefault(cls) ?? []).Select(f => Hash(root, f)));
        }

        var args = TestTargets.DotnetArgs(repo);
        var filter = repo.Config.Tickets.TestFilter;
        var work = Path.Combine(root, ".stangent", "switch-off");
        var jobs = Math.Max(1, Math.Min(options.Jobs, Math.Max(1, todo.Count)));
        var slots = new BlockingCollection<string>();
        var baselines = new ConcurrentDictionary<(string, string), string?>();
        try
        {
            for (var k = 0; k < jobs && todo.Count > 0; k++) slots.Add(Scratch(root, Path.Combine(work, $"slot{k}")));
            var done = 0;
            Parallel.ForEach(todo, new ParallelOptions { MaxDegreeOfParallelism = jobs }, item =>
            {
                var slot = slots.Take();
                try
                {
                    foreach (var v in Check(slot, item.Target, item.Classes)) verdicts.Add(v);
                }
                finally { slots.Add(slot); }
                progress?.Invoke($"[{Interlocked.Increment(ref done)}/{todo.Count}] {item.Target.ExitFile}:{item.Target.ExitLine}");
            });
        }
        finally
        {
            foreach (var slot in slots) Exec(root, $"git worktree remove --force {Quote(slot)}", TimeSpan.FromMinutes(2));
            Exec(root, "git worktree prune", TimeSpan.FromMinutes(1));
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        // Verdicts this run didn't revisit stay, unless their place is gone from the scope's exits.
        var result = new TestChecks();
        var seen = verdicts.Select(v => (v.File, v.Line, v.Class)).ToHashSet();
        result.Items.AddRange(verdicts);
        if (options.Only is not null || options.Max is not null) result.Items.AddRange(previous.Items.Where(v => !seen.Contains((v.File, v.Line, v.Class))));
        result.Save(root);
        var mine = verdicts.ToList();
        return new JsonObject
        {
            ["file"] = TestChecks.RelativePath, ["exits"] = ordered.Count, ["pairs"] = mine.Count,
            ["byVerdict"] = new JsonObject([.. mine.GroupBy(v => v.Verdict).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => KeyValuePair.Create(g.Key, (JsonNode?)g.Count()))]),
            ["assertNamesError"] = mine.Count(v => v.AssertNamesError), ["jobs"] = jobs, ["seconds"] = Math.Round(started.Elapsed.TotalSeconds),
        };

        IEnumerable<CheckVerdict> Check(string slot, Target t, List<string> classes)
        {
            var exitHash = Hash(root, t.ExitFile);
            var path = Path.Combine(slot, t.Kind == "throw" ? t.ExitFile : t.Condition.File);
            var original = File.ReadAllText(path);
            var switchedText = Switched(original, t.Kind, t.ExitLine, t.Condition).Text!;
            var output = new List<CheckVerdict>();
            try
            {
                File.WriteAllText(path, switchedText);
                foreach (var project in classes.Select(c => runner[c].Project).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
                {
                    // The project must build in this slot as it is first: a broken scratch is never a verdict on the switch.
                    var baseline = baselines.GetOrAdd((slot, project), key =>
                    {
                        File.WriteAllText(path, original);
                        var (bc, blog) = Exec(slot, $"dotnet build {Quote(project)} {args} -nologo -v q", TimeSpan.FromMinutes(30));
                        File.WriteAllText(path, switchedText);
                        return bc == 0 ? null : LastLines(blog, 2);
                    });
                    if (baseline is not null)
                    {
                        foreach (var cls in classes.Where(c => runner[c].Project == project))
                            output.Add(new CheckVerdict(t.ExitFile, t.ExitLine, cls, CheckVerdict.NotRun, "the scratch worktree doesn't build as it is: " + baseline,
                                AssertNames(root, classFiles.GetValueOrDefault(cls) ?? [], t.What), exitHash, exitHash + ":" + string.Join(",", (classFiles.GetValueOrDefault(cls) ?? []).Select(f => Hash(root, f)))));
                        continue;
                    }
                    var (code, log) = Exec(slot, $"dotnet build {Quote(project)} {args} -nologo -v q", TimeSpan.FromMinutes(20));
                    foreach (var cls in classes.Where(c => runner[c].Project == project))
                    {
                        var files = classFiles.GetValueOrDefault(cls) ?? [];
                        var fp = exitHash + ":" + string.Join(",", files.Select(f => Hash(root, f)));
                        var assertNames = AssertNames(root, files, t.What);
                        if (code != 0) { output.Add(new CheckVerdict(t.ExitFile, t.ExitLine, cls, CheckVerdict.DoesntCompile, "switched off, the code doesn't compile: " + LastLines(log, 2), assertNames, exitHash, fp)); continue; }
                        var only = $"FullyQualifiedName~{runner[cls].Filter}";
                        var f = filter is { Length: > 0 } ? $"({only})&({filter})" : only;
                        var (_, run) = Exec(slot, $"dotnet test {Quote(project)} {Properties(args)} --no-build --filter {Quote(f)}", TimeSpan.FromMinutes(10));
                        var failed = Count(FailedRx(), run);
                        var passed = Count(PassedRx(), run);
                        output.Add(failed > 0 ? new CheckVerdict(t.ExitFile, t.ExitLine, cls, CheckVerdict.Checks, null, assertNames, exitHash, fp)
                            : passed > 0 ? new CheckVerdict(t.ExitFile, t.ExitLine, cls, CheckVerdict.RunsOnly, null, assertNames, exitHash, fp)
                            : new CheckVerdict(t.ExitFile, t.ExitLine, cls, CheckVerdict.NotRun, "no test ran: " + LastLines(run, 2), assertNames, exitHash, fp));
                    }
                }
            }
            finally { File.WriteAllText(path, original); }
            return output;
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

    /// <summary>A scratch worktree at HEAD with the checkout's modified and untracked C# files copied in.</summary>
    static string Scratch(string root, string path)
    {
        if (Directory.Exists(path)) { Exec(root, $"git worktree remove --force {Quote(path)}", TimeSpan.FromMinutes(2)); if (Directory.Exists(path)) Directory.Delete(path, true); }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var (code, log) = Exec(root, $"git worktree add --detach {Quote(path)} HEAD", TimeSpan.FromMinutes(5));
        if (code != 0) throw new StangentException("git", "Couldn't make a scratch worktree: " + LastLines(log, 2));
        // Every tracked file the checkout changed (a pinned global.json too), and its untracked code and build files;
        // never Stangent's own output.
        var (_, tracked) = Exec(root, "git diff --name-only HEAD", TimeSpan.FromMinutes(2));
        var (_, untracked) = Exec(root, "git ls-files --others --exclude-standard", TimeSpan.FromMinutes(2));
        static IEnumerable<string> Lines(string s) => s.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var copy = Lines(tracked).Concat(Lines(untracked).Where(f => BuildFile().IsMatch(f)))
            .Where(f => !f.StartsWith(".stangent/", StringComparison.Ordinal) && !f.StartsWith("specs/", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal);
        foreach (var file in copy)
        {
            var from = Path.Combine(root, file);
            if (!File.Exists(from)) continue;
            var to = Path.Combine(path, file);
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

    [GeneratedRegex(@"Passed:\s+(\d+)")]
    private static partial Regex PassedRx();

    [GeneratedRegex(@"Failed:\s+(\d+)")]
    private static partial Regex FailedRx();

    [GeneratedRegex(@"\.(cs|csproj|props|targets)$|(^|/)(global\.json|nuget\.config|NuGet\.Config)$")]
    private static partial Regex BuildFile();

    [GeneratedRegex(@"\bthrow\s+(?=[^;\s])")]
    private static partial Regex ThrowRx();

    [GeneratedRegex(@"throws (\w+)")]
    private static partial Regex ThrowsRx();

    [GeneratedRegex(@"Assert|Should|Throws|Expect|Verify", RegexOptions.IgnoreCase)]
    private static partial Regex AssertRx();
}
