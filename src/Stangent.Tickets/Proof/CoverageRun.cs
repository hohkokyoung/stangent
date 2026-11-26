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
        var classes = TestCases.Find(graph, root)
            .Where(id => nodes[id].File!.EndsWith(".cs", StringComparison.Ordinal) && TestCases.ClassOf(id) is not null && nodes[id].Project is not null)
            .GroupBy(id => (Class: TestCases.ClassOf(id)!, Project: ProjectPath(nodes[id].Project!)))
            .Select(g => (g.Key.Class, g.Key.Project, Cases: g.Count()))
            .Where(c => options.Only is null || c.Class.Contains(options.Only, StringComparison.Ordinal))
            .OrderBy(c => c.Class, StringComparer.Ordinal).ThenBy(c => c.Project, StringComparer.Ordinal).ToList();
        if (options.MaxClasses is int max) classes = [.. classes.Take(max)];

        // Repo files by name, for reports that name files relative to a source root they don't give ("./").
        var known = Known(graph);
        var args = TestTargets.DotnetArgs(repo);
        var coverage = new TestCoverage { Commit = graph.Commit };
        var built = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var project in classes.Select(c => c.Project).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var (code, output) = Exec(root, $"dotnet build {Quote(project)} {args} -nologo -v q", TimeSpan.FromMinutes(20));
            built[project] = code == 0 ? null : "the test project didn't build: " + LastLines(output, 3);
            progress?.Invoke($"build {project}: {(code == 0 ? "ok" : "failed")}");
        }

        var work = Path.Combine(root, ".stangent", "coverage-runs");
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        var results = new ConcurrentBag<(string Class, string Project, int Ran, int Failed, Dictionary<string, SortedSet<int>> Lines, Dictionary<string, bool> Files, string? Why)>();
        var done = 0;
        var filter = repo.Config.Tickets.TestFilter;
        Parallel.ForEach(classes.Select((c, i) => (c, i)), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, options.Jobs) }, item =>
        {
            var (c, i) = item;
            if (built[c.Project] is { } failed) { results.Add((c.Class, c.Project, 0, 0, [], [], failed)); return; }
            var dir = Path.Combine(work, i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var only = $"FullyQualifiedName~{c.Class}.";
            var f = filter is { Length: > 0 } ? $"({only})&({filter})" : only;
            var cmd = $"dotnet test {Quote(c.Project)} --no-build --filter {Quote(f)} --collect {Quote("XPlat Code Coverage")} --results-directory {Quote(dir)}"
                + $" -- {Quote("DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.ExcludeByFile=**/Migrations/*.cs")}"
                + $" {Quote("DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Exclude=[*.Tests]*,[*.Test]*,[*.Test.Common]*")}";
            var (_, output) = Exec(root, cmd, ClassTimeout);
            var passed = Count(PassedRx(), output);
            var failedN = Count(FailedRx(), output);
            var (lines, files) = Read(dir, root, known);
            var why = passed + failedN == 0 ? (output.Contains("No test matches", StringComparison.Ordinal) ? "no test matched (filtered out or skipped)" : "nothing ran: " + LastLines(output, 2)) : null;
            results.Add((c.Class, c.Project, passed + failedN, failedN, lines, files, why));
            try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            var n = Interlocked.Increment(ref done);
            progress?.Invoke($"[{n}/{classes.Count}] {(why is null ? $"ran {passed + failedN}" : why)} {c.Class}");
        });
        try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }

        var instrumented = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var r in results.OrderBy(r => r.Class, StringComparer.Ordinal).ThenBy(r => r.Project, StringComparer.Ordinal))
        {
            foreach (var file in r.Files.Keys) instrumented.Add(file);
            if (r.Why is { } why) coverage.NotRun.Add((r.Class, why));
            else coverage.Classes.Add(new CoveredClass(r.Class, r.Project, r.Ran, r.Failed, r.Lines));
        }
        foreach (var file in instrumented)
        {
            var path = Path.Combine(root, file);
            if (File.Exists(path)) coverage.Files[file] = TestCoverage.Hash(File.ReadAllText(path));
        }
        coverage.Save(root);
        return new JsonObject
        {
            ["file"] = ".stangent/coverage.json", ["commit"] = coverage.Commit, ["classes"] = classes.Count,
            ["ran"] = coverage.Classes.Count, ["notRun"] = coverage.NotRun.Count,
            ["withFailingTests"] = coverage.Classes.Count(c => c.Failed > 0), ["filesInstrumented"] = coverage.Files.Count,
            ["jobs"] = options.Jobs, ["seconds"] = Math.Round(started.Elapsed.TotalSeconds),
        };
    }

    /// <summary>The graph's project id ("project:src/X/X.csproj") as the project file's repo path.</summary>
    static string ProjectPath(string project) => project.StartsWith("project:", StringComparison.Ordinal) ? project["project:".Length..] : project;

    /// <summary>Every cobertura report under <paramref name="dir"/>: the repo lines run, and every repo file instrumented.</summary>
    internal static ILookup<string, string> Known(CodeGraph graph) =>
        graph.AllNodes.Select(n => n.File).OfType<string>().Where(f => f.EndsWith(".cs", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal)
            .ToLookup(f => Path.GetFileName(f), StringComparer.Ordinal);

    internal static (Dictionary<string, SortedSet<int>> Lines, Dictionary<string, bool> Files) Read(string dir, string root, ILookup<string, string> known)
    {
        var lines = new Dictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        var files = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (!Directory.Exists(dir)) return (lines, files);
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
                else
                {
                    // Relative to a root the report doesn't give: the one graph file whose path ends with the name.
                    var tail = name.TrimStart('.', '/');
                    var hits = known[Path.GetFileName(tail)].Where(f => f == tail || f.EndsWith("/" + tail, StringComparison.Ordinal)).Take(2).ToList();
                    if (hits.Count == 1) rel = hits[0];
                }
                if (rel is null) continue;
                files[rel] = true;
                foreach (var l in cls.Descendants("line"))
                    if ((int?)l.Attribute("hits") > 0 && (int?)l.Attribute("number") is int n)
                    {
                        if (!lines.TryGetValue(rel, out var set)) lines[rel] = set = [];
                        set.Add(n);
                    }
            }
        }
        return (lines, files);
    }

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

    static int Count(Regex rx, string output) => rx.Match(output) is { Success: true } m ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;

    static string LastLines(string output, int n) => string.Join(" ", output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(n));

    static string Quote(string s) => Regex.IsMatch(s, @"^[A-Za-z0-9_./:=@+,-]+$") ? s : "'" + s.Replace("'", "'\\''") + "'";

    [GeneratedRegex(@"Passed:\s+(\d+)")]
    private static partial Regex PassedRx();

    [GeneratedRegex(@"Failed:\s+(\d+)")]
    private static partial Regex FailedRx();
}
