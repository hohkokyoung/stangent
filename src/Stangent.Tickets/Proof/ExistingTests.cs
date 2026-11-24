using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Graph;
using Git = Stangent.Tickets.Fix.Git;

namespace Stangent.Tickets.Proof;

/// <summary>
/// D447 (a): an agent that writes tests (the bug reproducer, the feature test writer) writes and corrects only its own new
/// tests, never an existing one. Code checks the checkout after each of its calls, first try and retry alike: every
/// tracked file changed since the step was prepared must be one of the agent's own test files, and in one that already
/// existed the change may only add lines: no line at HEAD changed or removed, and nothing added inside an existing test's
/// body (when the code graph has that file as HEAD has it). Files a person had already changed before the step was
/// prepared, and left as they were, are theirs and pass.
/// </summary>
public static partial class ExistingTests
{
    /// <summary>The tracked files already changed in the checkout before the agent runs (a person's own work), with
    /// their hashes; empty outside a git checkout.</summary>
    public static JsonObject Snapshot(string root)
    {
        var o = new JsonObject();
        foreach (var f in Changed(root) ?? []) o[f] = Hash(root, f);
        return o;
    }

    /// <summary>What the agent changed that it may not, each as an error for its retry; empty when nothing (or outside a
    /// git checkout, where there's nothing to compare with). <paramref name="own"/>: its own test files, relative to the
    /// repo.</summary>
    public static List<string> Problems(StangentRepo repo, JsonObject? before, IReadOnlyCollection<string> own)
    {
        var errors = new List<string>();
        var changed = Changed(repo.Root);
        if (changed is null) return errors;
        CodeGraph? graph = null;
        var loaded = false;
        foreach (var f in changed)
        {
            if (before?[f] is JsonValue h && (string?)h == Hash(repo.Root, f)) continue;
            if (own.Contains(f) && File.Exists(Path.Combine(repo.Root, f)))
            {
                if (!loaded) { graph = GraphStore.Load(GraphStore.PathFor(repo)); loaded = true; }
                errors.AddRange(AddedOnly(repo.Root, f, graph));
            }
            else errors.Add($"`{f}` is an existing file and was changed: write and correct only your own new test, never an existing test or file (D447). Undo that change.");
        }
        return errors;
    }

    /// <summary>Tracked files that differ from HEAD (staged or not, deleted too), relative to the repo; stangent's own
    /// folder left out. Null outside a git checkout or before its first commit.</summary>
    static List<string>? Changed(string root)
    {
        var r = Git.Run(root, "diff", "--name-only", "--relative", "-z", "HEAD");
        if (!r.Ok) return null;
        return [.. r.Out.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Replace('\\', '/'))
            .Where(p => p != ".stangent" && !p.StartsWith(".stangent/", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
    }

    static string Hash(string root, string file) =>
        File.Exists(Path.Combine(root, file)) ? CanonicalJson.Hash(File.ReadAllText(Path.Combine(root, file)).Replace("\r\n", "\n")) : "deleted";

    [GeneratedRegex(@"^@@ -(\d+)(?:,(\d+))? \+\d+(?:,\d+)? @@")]
    private static partial Regex Hunk();

    /// <summary>An existing file the agent put its test in: only added lines, none inside an existing test's body.</summary>
    static IEnumerable<string> AddedOnly(string root, string file, CodeGraph? graph)
    {
        var diff = Git.Run(root, "diff", "-U0", "--no-color", "--no-ext-diff", "--ignore-cr-at-eol", "HEAD", "--", file);
        if (!diff.Ok) yield break;
        // The graph's test spans count only when the graph read this file as HEAD has it.
        var tests = graph?.Commit is { Length: > 0 } gc && Git.Run(root, "diff", "--quiet", gc, "HEAD", "--", file).Ok
            ? graph!.AllNodes.Where(n => n.IsTest && n.Kind == NodeKind.Method && n.File == file && n.Line > 0 && n.EndLine > n.Line).ToList()
            : [];
        // HEAD's lines, to tell a test whose body opens on its first line (`test('x', () => {`, D448 fresh check).
        var head = tests.Count == 0 ? [] : (Git.Run(root, "show", $"HEAD:./{file}") is { Ok: true } shown ? shown.Out.Replace("\r\n", "\n").Split('\n') : []);
        bool Opens(int line) => line >= 1 && line <= head.Length && head[line - 1].TrimEnd().EndsWith('{');
        var lines = diff.Out.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var m = Hunk().Match(lines[i]);
            if (!m.Success) continue;
            var at = int.Parse(m.Groups[1].Value);
            var count = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 1;
            if (count > 0)
            {
                var old = lines.Skip(i + 1).FirstOrDefault(l => l.StartsWith('-'))?[1..].Trim() ?? "";
                yield return $"`{file}` already existed, and its line{(count > 1 ? $"s {at}–{at + count - 1} were" : $" {at} was")} changed or removed (`{Short(old)}`): "
                    + "add your test beside the existing ones and leave every existing line as it is; never change an existing test (D447).";
                continue;
            }
            // Lines added after line `at`: inside a test when both neighbours are lines of its body, or right after its
            // first line when that line opens the body. Not right before its last line: git's diff may slide an honest
            // test added after it there, and a line after the test's last statement can't change what it checked.
            if (tests.FirstOrDefault(t => (t.Line < at || (t.Line == at && Opens(at))) && at + 1 < t.EndLine) is { } inside)
                yield return $"`{file}`: lines were added after line {at}, inside the existing test `{inside.Name}` (lines {inside.Line}–{inside.EndLine}): "
                    + "write your own test beside it; never change an existing test (D447).";
        }
    }

    static string Short(string s) => s.Length <= 80 ? s : s[..77] + "…";
}
