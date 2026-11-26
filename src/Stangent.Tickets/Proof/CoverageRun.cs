using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Stangent.Core;
using Stangent.Graph;

namespace Stangent.Tickets.Proof;

/// <summary>
/// D495, Phase 5 layer 1: <c>stangent tests coverage</c>. Runs every C# test class the graph holds once, alone, with line
/// coverage (coverlet's collector, which the repo's test projects carry), in parallel, and writes <c>.stangent/coverage.json</c>:
/// per class the repo lines it ran, and a hash of every file instrumented. Database migrations and test assemblies are left
/// out of the instrumentation (Kavita's migrations made one test take ~250 s instead of 8). The repo's own test filter
/// (<c>tickets.testFilter</c>) and build arguments (<see cref="TestTargets.DotnetArgs"/>) apply. A class that doesn't run says why.
/// </summary>
public static partial class CoverageRun
{
    public static readonly TimeSpan ClassTimeout = TimeSpan.FromMinutes(10);

    public sealed record Options(int Jobs, int? MaxClasses = null, string? Only = null);

    public static JsonObject Run(StangentRepo repo, CodeGraph graph, Options options, Action<string>? progress = null)
    {
        var started = Stopwatch.StartNew();
        var root = repo.Root;
        var nodes = graph.AllNodes.DistinctBy(n => n.Id).ToDictionary(n => n.Id, StringComparer.Ordinal);
        var classes = Classes(graph, root, nodes)
            .Where(c => options.Only is null || c.Class.Contains(options.Only, StringComparison.Ordinal))
            .OrderBy(c => c.Class, StringComparer.Ordinal).ThenBy(c => c.Project, StringComparer.Ordinal).ToList();
        if (options.MaxClasses is int max) classes = [.. classes.Take(max)];

        // Repo files by name, for reports that name files relative to a source root they don't give ("./").
        var known = Known(graph);
        var args = TestTargets.DotnetArgs(repo);
        var coverage = new TestCoverage { Commit = graph.Commit };
        // Hashed before any test runs, so a file edited during a long run reads as changed, not as measured (fresh check).
        var before = known.SelectMany(g => g).Distinct(StringComparer.Ordinal)
            .Select(f => (f, Path.Combine(root, f))).Where(x => File.Exists(x.Item2))
            .ToDictionary(x => x.f, x => TestCoverage.Hash(File.ReadAllText(x.Item2)), StringComparer.Ordinal);
        var built = new Dictionary<string, string?>(StringComparer.Ordinal);
        var output = new Dictionary<string, string>(StringComparer.Ordinal); // project → its built test assembly
        var adapters = new Dictionary<string, string>(StringComparer.Ordinal); // project → its coverlet collector folder
        foreach (var project in classes.Select(c => c.Project).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var (code, log) = Exec(root, $"dotnet build {Quote(project)} {args} -nologo -v q", TimeSpan.FromMinutes(20));
            built[project] = code == 0 ? null : "the test project didn't build: " + LastLines(log, 3);
            if (code == 0)
            {
                // The built assembly, and the repo's own coverlet collector: a copied output folder doesn't carry it.
                var query = $"dotnet msbuild {Quote(project)} -getProperty:TargetPath -getProperty:TargetFramework -getProperty:TargetFrameworks -getProperty:NuGetPackageRoot -getItem:PackageReference {Properties(args)} -nologo";
                var (pc, json) = Exec(root, query, TimeSpan.FromMinutes(2));
                var (dll, adapter) = pc == 0 ? Locate(json) : ("", null);
                // A multi-targeted project has no single TargetPath: ask again for one of its frameworks (Sonarr).
                if (pc == 0 && dll.Length == 0 && Framework(json) is { } tfm)
                {
                    (pc, json) = Exec(root, query + " -p:TargetFramework=" + tfm, TimeSpan.FromMinutes(2));
                    (dll, adapter) = pc == 0 ? Locate(json) : ("", null);
                }
                if (!File.Exists(dll)) built[project] = "couldn't find the built test assembly (msbuild -getProperty:TargetPath)";
                else if (adapter is null) built[project] = "the test project doesn't reference coverlet.collector, so no coverage can be taken";
                else { output[project] = dll; adapters[project] = adapter; }
            }
            progress?.Invoke($"build {project}: {(built[project] is null ? "ok" : "failed")}");
        }

        var work = Path.Combine(root, ".stangent", "coverage-runs");
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        var results = new ConcurrentBag<(string Class, string Project, int Ran, int Failed, Dictionary<string, SortedSet<int>> Lines, Dictionary<string, SortedSet<int>> Partial, Dictionary<string, bool> Files, string? Why)>();
        var done = 0;
        var filter = repo.Config.Tickets.TestFilter;
        // Coverlet rewrites the test output's assemblies in place while a run lasts, so two runs of one output folder at once
        // corrupt each other (Kavita: empty lines and crashed hosts). Each job slot runs from its own copy of the folder.
        var jobs = Math.Max(1, options.Jobs);
        var slots = new System.Collections.Concurrent.BlockingCollection<int>();
        for (var k = 0; k < jobs; k++) slots.Add(k);
        var copies = new ConcurrentDictionary<(int, string), string>();
        Parallel.ForEach(classes.Select((c, i) => (c, i)), new ParallelOptions { MaxDegreeOfParallelism = jobs }, item =>
        {
            var (c, i) = item;
            if (built[c.Project] is { } failed) { results.Add((c.Class, c.Project, 0, 0, [], [], [], failed)); return; }
            var slot = slots.Take();
            try { RunOne(c, i, slot); }
            finally { slots.Add(slot); }
        });

        void RunOne((string Class, string Project, string Filter) c, int i, int slot)
        {
            var dll = output[c.Project];
            var from = Path.GetDirectoryName(dll)!;
            var copy = copies.GetOrAdd((slot, from), key =>
            {
                var to = Path.Combine(work, $"slot{slot}", TestCoverage.Hash(from)[..12]);
                CopyTree(from, to);
                return to;
            });
            var dir = Path.Combine(work, i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var only = $"FullyQualifiedName~{c.Filter}";
            var f = filter is { Length: > 0 } ? $"({only})&({filter})" : only;
            var cmd = $"dotnet test {Quote(Path.Combine(copy, Path.GetFileName(dll)))} --test-adapter-path {Quote(adapters[c.Project])} --filter {Quote(f)} --collect {Quote("XPlat Code Coverage")} --results-directory {Quote(dir)}"
                + $" -- {Quote("DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.ExcludeByFile=**/Migrations/*.cs")}"
                + $" {Quote("DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Exclude=[*.Tests]*,[*.Test]*,[*.Test.Common]*")}";
            var (_, log) = Exec(root, cmd, ClassTimeout);
            var passed = Count(PassedRx(), log);
            var failedN = Count(FailedRx(), log);
            var (lines, partial, files) = Read(dir, root, known);
            var skipped = Count(SkippedRx(), log);
            var why = passed + failedN > 0 ? null
                : skipped > 0 ? $"every test skipped here ({skipped}: a platform or category the run doesn't meet)"
                : log.Contains("No test matches", StringComparison.Ordinal) ? "no test matched (filtered out by the repo's test filter, or abstract)"
                : "nothing ran: " + LastLines(log, 2);
            results.Add((c.Class, c.Project, passed + failedN, failedN, lines, partial, files, why));
            try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            var n = Interlocked.Increment(ref done);
            progress?.Invoke($"[{n}/{classes.Count}] {(why is null ? $"ran {passed + failedN}{(failedN > 0 ? $", {failedN} failed" : "")}" : why)} {c.Class}");
        }
        try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }

        var instrumented = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var r in results.OrderBy(r => r.Class, StringComparer.Ordinal).ThenBy(r => r.Project, StringComparer.Ordinal))
        {
            foreach (var file in r.Files.Keys) instrumented.Add(file);
            if (r.Why is { } why) coverage.NotRun.Add((r.Class, why));
            else coverage.Classes.Add(new CoveredClass(r.Class, r.Project, r.Ran, r.Failed, r.Lines) { Partial = r.Partial });
        }
        foreach (var file in instrumented)
            if (before.TryGetValue(file, out var hash)) coverage.Files[file] = hash;
        coverage.Save(root);
        return new JsonObject
        {
            ["file"] = ".stangent/coverage.json", ["commit"] = coverage.Commit, ["classes"] = classes.Count,
            ["ran"] = coverage.Classes.Count, ["notRun"] = coverage.NotRun.Count,
            ["withFailingTests"] = coverage.Classes.Count(c => c.Failed > 0), ["filesInstrumented"] = coverage.Files.Count,
            ["jobs"] = options.Jobs, ["seconds"] = Math.Round(started.Elapsed.TotalSeconds),
        };
    }

    /// <summary>
    /// The test classes to run: every class holding a test case, plus every class deriving from one (NUnit runs a base
    /// fixture's tests under each derived class's name), each with its runner name: a nested class <c>Outer+Inner</c>, a generic
    /// one <c>Fixture&lt;</c> (its instantiations), else <c>Namespace.Class.</c> (fresh check).
    /// </summary>
    internal static List<(string Class, string Project, string Filter)> Classes(CodeGraph graph, string root, Dictionary<string, Node> nodes)
    {
        var types = nodes.Values.Where(n => n.Kind == NodeKind.Type).ToDictionary(n => TypeName(n.Id), n => n, StringComparer.Ordinal);
        var containedIn = graph.AllEdges.Where(e => e.Kind == EdgeKind.Contains && nodes.TryGetValue(e.Source, out var s) && s.Kind == NodeKind.Type)
            .GroupBy(e => e.Target, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Source, StringComparer.Ordinal);
        var derived = graph.AllEdges.Where(e => e.Kind == EdgeKind.Inherits).ToLookup(e => e.Target, e => e.Source, StringComparer.Ordinal);
        var found = new Dictionary<string, (string Class, string Project)>(StringComparer.Ordinal);
        foreach (var id in TestCases.Find(graph, root))
        {
            var n = nodes[id];
            if (!n.File!.EndsWith(".cs", StringComparison.Ordinal) || n.Project is null || TestCases.ClassOf(id) is not { } cls) continue;
            found.TryAdd(cls, (cls, ProjectPath(n.Project)));
            if (!types.TryGetValue(cls, out var type)) continue;
            var queue = new Queue<string>([type.Id]);
            var seen = new HashSet<string>(StringComparer.Ordinal) { type.Id };
            while (queue.TryDequeue(out var t))
                foreach (var d in derived[t])
                    if (seen.Add(d) && nodes.TryGetValue(d, out var dn) && dn.Project is not null)
                    {
                        found.TryAdd(TypeName(d), (TypeName(d), ProjectPath(dn.Project)));
                        queue.Enqueue(d);
                    }
        }
        return [.. found.Values.Select(c => (c.Class, c.Project, Filter(c.Class)))];

        string Filter(string cls)
        {
            var name = cls;
            // Nested: the runner writes Outer+Inner.
            if (types.TryGetValue(cls, out var t) && containedIn.TryGetValue(t.Id, out var outer)) name = TypeName(outer) + "+" + cls[(cls.LastIndexOf('.') + 1)..];
            var tick = name.IndexOf('`');
            return tick >= 0 ? name[..tick] + "<" : name + ".";
        }
    }

    /// <summary>"Project|T:Ns.Class" as "Ns.Class".</summary>
    static string TypeName(string id) => id.IndexOf("|T:", StringComparison.Ordinal) is var at and >= 0 ? id[(at + 3)..] : id;

    /// <summary>From <c>dotnet msbuild -getProperty… -getItem:PackageReference</c>'s JSON: the test assembly, and the folder of
    /// the coverlet.collector version the project references (null when it references none).</summary>
    internal static (string Dll, string? Adapter) Locate(string msbuildJson)
    {
        try
        {
            // msbuild prints the object from a line "{" to a line "}"; warnings may come before or after it.
            var lines = msbuildJson.Replace("\r", "").Split('\n');
            var first = Array.FindIndex(lines, l => l.TrimEnd() == "{");
            var last = Array.FindLastIndex(lines, l => l.TrimEnd() == "}");
            if (first < 0 || last < first) return ("", null);
            var j = JsonNode.Parse(string.Join('\n', lines[first..(last + 1)]))!;
            var dll = (string?)j["Properties"]?["TargetPath"] ?? "";
            var packages = (string?)j["Properties"]?["NuGetPackageRoot"] ?? "";
            var collector = j["Items"]?["PackageReference"]?.AsArray().FirstOrDefault(i => string.Equals((string?)i!["Identity"], "coverlet.collector", StringComparison.OrdinalIgnoreCase));
            var version = (string?)collector?["Version"];
            if (version is null || packages.Length == 0) return (dll, null);
            // build/<framework>: the test's own framework, else netstandard2.0 (older versions), else the newest there.
            var build = Path.Combine(packages, "coverlet.collector", version.ToLowerInvariant(), "build");
            if (!Directory.Exists(build)) return (dll, null);
            var tfm = (string?)j["Properties"]?["TargetFramework"] ?? "";
            var dirs = Directory.GetDirectories(build).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToList();
            var pick = dirs.Contains(tfm) ? tfm : dirs.Contains("netstandard2.0") ? "netstandard2.0" : dirs.LastOrDefault();
            return (dll, pick is null ? null : Path.Combine(build, pick));
        }
        catch (System.Text.Json.JsonException) { return ("", null); }
    }

    /// <summary>A multi-targeted project's framework to run: the first that isn't Windows-only.</summary>
    internal static string? Framework(string msbuildJson)
    {
        var lines = msbuildJson.Replace("\r", "").Split('\n');
        var first = Array.FindIndex(lines, l => l.TrimEnd() == "{");
        var last = Array.FindLastIndex(lines, l => l.TrimEnd() == "}");
        if (first < 0 || last < first) return null;
        try
        {
            var all = (string?)JsonNode.Parse(string.Join('\n', lines[first..(last + 1)]))?["Properties"]?["TargetFrameworks"] ?? "";
            return all.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault(t => !t.Contains("windows", StringComparison.OrdinalIgnoreCase));
        }
        catch (System.Text.Json.JsonException) { return null; }
    }

    static void CopyTree(string from, string to)
    {
        foreach (var d in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, d)));
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories)) File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)), true);
    }

    /// <summary>The graph's project id ("project:src/X/X.csproj") as the project file's repo path.</summary>
    static string ProjectPath(string project) => project.StartsWith("project:", StringComparison.Ordinal) ? project["project:".Length..] : project;

    /// <summary>Every cobertura report under <paramref name="dir"/>: the repo lines run, and every repo file instrumented.</summary>
    internal static ILookup<string, string> Known(CodeGraph graph) =>
        graph.AllNodes.Select(n => n.File).OfType<string>().Where(f => f.EndsWith(".cs", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal)
            .ToLookup(f => Path.GetFileName(f), StringComparer.Ordinal);

    internal static (Dictionary<string, SortedSet<int>> Lines, Dictionary<string, SortedSet<int>> Partial, Dictionary<string, bool> Files) Read(string dir, string root, ILookup<string, string> known)
    {
        var lines = new Dictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        var partial = new Dictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        var files = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (!Directory.Exists(dir)) return (lines, partial, files);
        var realRoot = Path.GetFullPath(root).TrimEnd('/') + "/";
        foreach (var xml in Directory.EnumerateFiles(dir, "coverage.cobertura.xml", SearchOption.AllDirectories))
        {
            XDocument doc;
            try { doc = XDocument.Load(xml); }
            catch (System.Xml.XmlException) { continue; }
            var sources = doc.Descendants("source").Select(s => s.Value).Where(s => Path.IsPathRooted(s)).ToList();
            foreach (var cls in doc.Descendants("class"))
            {
                var name = ((string?)cls.Attribute("filename") ?? "").Replace('\\', '/');
                var full = Path.IsPathRooted(name) ? name : sources.Select(s => Path.Combine(s, name)).FirstOrDefault(File.Exists);
                string? rel = null;
                if (full is not null && Path.GetFullPath(full) is var abs && abs.StartsWith(realRoot, StringComparison.Ordinal)) rel = abs[realRoot.Length..].Replace('\\', '/');
                else rel = BySuffix(name, known); // relative to a root the report doesn't give, or a deterministic /_/ path
                if (rel is null) continue;
                files[rel] = true;
                foreach (var l in cls.Descendants("line"))
                    if ((int?)l.Attribute("hits") > 0 && (int?)l.Attribute("number") is int n)
                    {
                        if (!lines.TryGetValue(rel, out var set)) lines[rel] = set = [];
                        set.Add(n);
                        // A line whose branches weren't all taken: an exit sharing it with its condition may not have run.
                        if ((string?)l.Attribute("branch") == "True" && (string?)l.Attribute("condition-coverage") is { } cc && !cc.StartsWith("100%", StringComparison.Ordinal))
                        {
                            if (!partial.TryGetValue(rel, out var p)) partial[rel] = p = [];
                            p.Add(n);
                        }
                    }
            }
        }
        return (lines, partial, files);
    }

    /// <summary>A report's file name as the one graph file it names: through the shortest unique path suffix, so a
    /// deterministic <c>/_/src/X/Foo.cs</c> or a <c>./X/Foo.cs</c> still finds <c>src/X/Foo.cs</c>; null when none or several.</summary>
    public static string? BySuffix(string name, ILookup<string, string> known)
    {
        var parts = name.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(p => p != ".").ToArray();
        if (parts.Length == 0) return null;
        var candidates = known[parts[^1]].ToList();
        for (var k = 0; k < parts.Length; k++)
        {
            var tail = string.Join('/', parts[k..]);
            var hits = candidates.Where(f => f == tail || f.EndsWith("/" + tail, StringComparison.Ordinal)).Take(2).ToList();
            if (hits.Count == 1) return hits[0];
            if (hits.Count > 1) return null;
        }
        return null;
    }

    /// <summary>Only the msbuild properties of the build's arguments, for <c>dotnet test --no-build</c>.</summary>
    static string Properties(string args) => string.Join(' ', Regex.Matches(args, @"'(?:[^']|'\\'')*'|\S+").Select(m => m.Value)
        .Where(a => a.TrimStart('\'').StartsWith("-p:", StringComparison.Ordinal) || a.TrimStart('\'').StartsWith("-property:", StringComparison.Ordinal)));

    static (int Code, string Output) Exec(string root, string command, TimeSpan timeout)
    {
        var psi = new ProcessStartInfo("/bin/sh") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add(command);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeout)) { p.Kill(entireProcessTree: true); return (-1, "timed out after " + timeout); }
        return (p.ExitCode, stdout.Result + stderr.Result);
    }

    /// <summary>Summed over every summary line (one per assembly or target framework).</summary>
    static int Count(Regex rx, string output) => rx.Matches(output).Sum(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));

    static string LastLines(string output, int n) => string.Join(" ", output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(n));

    static string Quote(string s) => Regex.IsMatch(s, @"^[A-Za-z0-9_./:=@+,-]+$") ? s : "'" + s.Replace("'", "'\\''") + "'";

    [GeneratedRegex(@"Passed:\s+(\d+)")]
    private static partial Regex PassedRx();

    [GeneratedRegex(@"Failed:\s+(\d+)")]
    private static partial Regex FailedRx();

    [GeneratedRegex(@"Skipped:\s+(\d+)")]
    private static partial Regex SkippedRx();
}
