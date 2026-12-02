using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Graph;
using Stangent.Tickets.Fix;
using Stangent.Tickets.Proof;

namespace Stangent.Tickets.Review;

public static partial class PrReview
{
    // ---- linters (D542 (1)) -----------------------------------------------------------------------------------------------

    sealed record LintFinding(string At, string Tool, string Rule, string Message);
    sealed record Lint(string Result, string Summary, List<LintFinding> Findings);

    /// <summary>The repo's linters and <c>DESIGN.md</c>'s legacy values on the changed files (D431, D429), as the fix loop's style
    /// check runs them, only reading. The files on disk must be the head's: the working tree, or a checkout at the head.</summary>
    static Lint Linters(string root, TestPick.Change change, ICommandRunner? runner)
    {
        if (change.HeadSha is { } head && Stangent.Graph.Git.Head(root) != head)
            return new("not-run", "linters not run: the checkout isn't at the head commit (check it out, or review the working tree)", []);
        var files = change.Files.Where(f => File.Exists(Path.Combine(root, f))).ToList();
        if (files.Count == 0) return new("skipped", "no changed file left to lint", []);
        var prefix = Stangent.Graph.Git.Run(root, "rev-parse --show-prefix")?.Trim() ?? "";
        var work = Path.Combine(root, ".stangent", "pr", "lint");
        var outcome = StyleCheck.RunAsync(root, root, prefix, change.BaseSha, files, work, runner ?? new ShellRunner(), CancellationToken.None, format: false)
            .GetAwaiter().GetResult();
        var found = (outcome.Added ?? []).Select(a => new LintFinding($"{a.File}:{Math.Max(1, a.Line)}", a.Tool, a.Rule, a.Message)).ToList();
        var result = outcome.Result switch { "failed" => "findings", var r => r };
        return new(result, outcome.Summary.Replace("the fix added", "this change adds", StringComparison.Ordinal), found);
    }

    // ---- the fix agent's run (D543) ---------------------------------------------------------------------------------------

    static class FixRuns
    {
        public static JsonArray Find(string root, TestPick.Change change)
        {
            var range = $"{change.BaseSha}..{change.HeadSha ?? "HEAD"}";
            var log = Stangent.Graph.Git.Run(root, $"log --format=%B%x00 {range}") ?? "";
            var keys = TrailerRx().Matches(log).Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal).ToList();
            var result = new JsonArray();
            foreach (var key in keys)
            {
                string? path = null;
                try { path = FixPaths.For(root, key).AgentRun; }
                catch (Stangent.Core.StangentException) { }
                if (path is null || !File.Exists(path))
                {
                    result.Add(new JsonObject { ["key"] = key, ["report"] = "missing", ["why"] = "fix agent's report not available here (it stays in the machine that ran `stangent fix`)" });
                    continue;
                }
                var run = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
                var checks = (run["checks"] as JsonArray ?? []).OfType<JsonObject>()
                    .GroupBy(c => (string?)c["name"] ?? "?", StringComparer.Ordinal).Select(g => g.Last())
                    .Select(c => (JsonNode)new JsonObject { ["name"] = (string?)c["name"], ["result"] = (string?)c["result"], ["summary"] = (string?)c["summary"] });
                var notSame = (run["looks"] as JsonArray ?? []).OfType<JsonObject>().SelectMany(l => l["places"] as JsonArray ?? []).OfType<JsonObject>()
                    .Where(p => (string?)p["answer"] == "not-same")
                    .Select(p => (JsonNode)new JsonObject { ["name"] = (string?)p["name"], ["why"] = (string?)p["why"], ["line"] = (string?)p["line"] });
                result.Add(new JsonObject
                {
                    ["key"] = key, ["report"] = "found", ["stop"] = (string?)run["stop"]?["reason"],
                    ["checks"] = new JsonArray([.. checks]), ["notSame"] = new JsonArray([.. notSame]),
                    ["testDisputed"] = run["testDisputed"]?.DeepClone(),
                });
            }
            return result;
        }
    }

    [GeneratedRegex(@"(?m)^Stangent-Fix:\s*([A-Za-z][A-Za-z0-9_]*-\d+)\s*$")]
    private static partial Regex TrailerRx();
}
