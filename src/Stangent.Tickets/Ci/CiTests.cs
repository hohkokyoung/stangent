using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Tickets.Proof;
using Stangent.Tickets.Review;

namespace Stangent.Tickets.Ci;

/// <summary>
/// Phase 7 layer 1 (D578, D579, D583, D584, <c>phases/7-cicd.md</c>): <c>stangent ci tests</c>, the tests job of a PR push.
/// The map of the base is built, the tests the change needs are picked from the map alone (D583; coverage when the checkout
/// has it), from where the branch left the base (D586), and run with the project's own test command and a filter made from
/// the pick; the full suite when the pick says so or when Stangent can't pick (its own fault never skips a test). Failing
/// tests post one line on the PR, edited in place, and the job is red; no AI runs (D579).
/// </summary>
public static partial class CiTests
{
    /// <summary>A filter longer than this runs the full suite instead: a command line has limits, and so much is most of it.</summary>
    public const int MaxFilterChars = 30_000;
    /// <summary>Hidden in the tests line, so a later run edits it.</summary>
    public const string Mark = "<!-- stangent:tests -->";
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(90);
    /// <summary>D584 (4): Stangent itself failed, not the tests and never what a review found: its job is red, nothing blocked.</summary>
    public const int FaultExit = 6;

    /// <summary>The merge run's pick (D578, D580): the whole suite, no map needed.</summary>
    public static JsonObject Full() => new() { ["level"] = 3, ["rules"] = new JsonArray(new JsonObject { ["rule"] = "merge", ["why"] = "every merge runs it (D580)" }) };
    static readonly StringComparer O = StringComparer.Ordinal;

    /// <param name="Pick">The map and the pick; it may throw, and then the full suite runs, said why.</param>
    /// <param name="TestCommand">The project's command for its whole suite (<c>dotnet test src/Sonarr.sln</c>).</param>
    /// <param name="Post">The PR to post the failing line on, with the posting account (D585); null: nothing posted.</param>
    public sealed record Options(Func<JsonObject> Pick, string TestCommand, ICommandRunner Runner, string? RepoFilter = null,
        (IGitHubApi Api, PrPost.Pull Pull, string? Me)? Post = null, Action<string>? Log = null, TimeSpan? RetryWait = null);

    /// <summary>What to run: the whole suite, nothing, or a filter; why; the classes it names.</summary>
    public sealed record Plan(string Run, string? Filter, IReadOnlyList<string> Classes, string Why, int Level, double? Share, IReadOnlyList<string> NotRun);

    public static JsonObject Run(StangentRepo repo, string head, Options o)
    {
        var log = o.Log ?? (_ => { });
        JsonObject? pick = null;
        Plan plan;
        try
        {
            pick = o.Pick();
            plan = PlanFor(pick);
        }
        // Any failure while picking (a map that didn't build, a malformed file) runs the full suite: Stangent's own fault never
        // skips a test (D584 (4); fresh check: a bad cast or JSON error crashed the job before).
        catch (Exception e) when (e is not OperationCanceledException)
        {
            plan = new Plan("all", null, [], $"Stangent couldn't pick the tests ({Clip(e.Message)}), so the full suite runs", 3, 1.0, []);
        }
        log($"tests: {plan.Why}");

        // Counts and failing names come from the runner's own TRX files: the printed output is kept only to its last 20,000
        // characters, so on a big suite it holds the last projects' lines alone (Sonarr's smoke run: 42 of hundreds counted).
        var trxDir = Path.Combine(repo.Root, ".stangent", "ci", "trx");
        string Command(string? filter) => o.TestCommand + (filter is { Length: > 0 } ? $" --filter {Quote(filter)}" : "")
            + $" --results-directory {Quote(trxDir)} --logger trx";
        CommandResult Exec(string cmd)
        {
            if (Directory.Exists(trxDir)) Directory.Delete(trxDir, recursive: true);
            Directory.CreateDirectory(trxDir);
            return o.Runner.RunAsync(cmd, repo.Root, Timeout).GetAwaiter().GetResult();
        }
        // A repo on Microsoft.Testing.Platform (global.json's test.runner) takes neither VSTest's --filter nor its TRX logger:
        // with them its runner runs no test and exits 5. Its own filter is worded per test library, not written yet, so the
        // test command alone runs the full suite there: slower, never a false red (D595).
        var mtp = UsesTestingPlatform(repo.Root);
        if (mtp && plan.Run == "some")
        {
            plan = plan with { Run = "all", Share = 1.0, Why = $"{plan.Why}; this repo runs its tests on Microsoft.Testing.Platform, whose filter Stangent doesn't write yet, so the full suite runs" };
            log($"tests: {plan.Why}");
        }
        var bare = o.TestCommand;
        var command = plan.Run switch
        {
            "none" => null,
            _ when mtp => bare,
            "all" => Command(o.RepoFilter),
            _ => Command(o.RepoFilter is { Length: > 0 } f ? $"({f})&({plan.Filter})" : plan.Filter!),
        };
        CommandResult? ran = null;
        var retried = false;
        if (command is not null)
        {
            ran = Exec(command);
            // D584 (3): a passing fault (NuGet or the network down while restoring) is tried once more; failing tests never are,
            // even when a test's own message says "timed out".
            // Only when no test ran at all: a feed warning (NU1801) beside a real failing test is never retried (fresh check).
            if (ran.ExitCode != 0 && !ran.TimedOut && Results(trxDir, ran.Output).Counts is null && Transient.IsRestore(ran.Output))
            {
                log($"tests: a passing fault ({Transient.WhatRestore(ran.Output)}); trying once more");
                Thread.Sleep(o.RetryWait ?? TimeSpan.FromSeconds(15));
                ran = Exec(command);
                retried = true;
            }
            // A filter that ran no test passed green with nothing checked (a class the runner names differently, a nested one):
            // the full suite instead, said so (fresh check). Whatever the exit code: a runner that ran nothing may exit 5 (D595).
            // A build that failed ran no test either, and is red for its own reason: no second run.
            // A failing test named with no totals line ran: never run again (D584 (3)).
            bool NoneRan(CommandResult r) => !r.TimedOut && !BuildFailed(r.Output) && Results(trxDir, r.Output) is { Counts: not { Total: > 0 }, Failed.Count: 0 };
            if (plan.Run == "some" && NoneRan(ran))
            {
                plan = plan with { Run = "all", Share = 1.0, Why = $"the picked filter ran no test ({plan.Classes.Count} class(es) named), so the full suite runs" };
                log($"tests: {plan.Why}");
                command = Command(o.RepoFilter);
                ran = Exec(command);
            }
            // Still none, with VSTest's arguments added: a runner that doesn't take them (Microsoft.Testing.Platform switched on
            // in a project file, where global.json doesn't say so). The test command alone (D595).
            if (command != bare && NoneRan(ran))
            {
                plan = plan with { Run = "all", Share = 1.0, Why = "the test command with VSTest's filter and TRX logger ran no test (a runner that doesn't take them, such as Microsoft.Testing.Platform), so the test command alone runs the full suite" };
                log($"tests: {plan.Why}");
                command = bare;
                ran = Exec(command);
            }
        }
        var passed = ran is null || ran.ExitCode == 0;
        var (counts, failed) = ran is null ? (null, []) : Results(trxDir, ran.Output);
        var commit = Short(head);

        JsonObject? posted = null;
        if (o.Post is { } p)
        {
            var body = passed
                ? ran is null
                    ? $"{Mark}\nNo test runs this change's code on `{commit}`: nothing ran. The review follows."   // D606: never "passed"
                    : $"{Mark}\nTests passed on `{commit}`: the review follows."
                : $"{Mark}\nTests failed on `{commit}`: the review runs once they pass." + (failed.Count > 0 ? $" Failing: {string.Join(", ", failed.Take(5).Select(n => $"`{n}`"))}{(failed.Count > 5 ? $" and {failed.Count - 5} more" : "")}." : "");
            // Passing with no failing line on the PR: nothing to say.
            // A GitHub failure here never changes the tests' result: the job is red or green for the tests alone.
            try { posted = CiComment.Upsert(p.Api, p.Pull.Repo, p.Pull.Number, Mark, body, p.Me, onlyEdit: passed); }
            catch (StangentException e) { posted = new JsonObject { ["comment"] = "failed", ["why"] = e.Message }; }
        }

        var share = plan.Share is { } s ? $", {s.ToString("P0", CultureInfo.InvariantCulture).Replace(" ", "")} of the suite" : "";
        var what = plan.Run switch
        {
            "none" => "no tests needed",
            "all" => "the full suite",
            _ => $"{plan.Classes.Count} test class(es) picked by the code map (level {plan.Level}{share})",
        };
        var time = ran is null ? "" : $" in {Minutes(ran.Ms)}";
        var outcome = ran is null ? "nothing to run" : ran.TimedOut ? $"timed out after {Minutes(ran.Ms)}"
            : passed ? $"passed{time}" + (counts is { } c0 ? $" ({c0.Passed} tests)" : "")
            : $"failed{time}" + (counts is { } c1 ? $" ({c1.Failed} of {c1.Total})" : "") + (failed.Count > 0 ? $": {string.Join(", ", failed.Take(3))}" : "");
        var line = $"Tests on `{commit}`: {what}, {outcome}.{(retried ? " Retried once after a passing fault." : "")}";
        CiSummary.Write(line, passed ? "notice" : "error");

        var result = new JsonObject
        {
            ["head"] = head, ["run"] = plan.Run, ["why"] = plan.Why, ["level"] = plan.Level, ["share"] = plan.Share,
            ["classes"] = new JsonArray([.. plan.Classes.Select(x => (JsonNode)x)]),
            ["notRun"] = new JsonArray([.. plan.NotRun.Select(x => (JsonNode)x)]),
            ["command"] = command, ["passed"] = passed, ["exitCode"] = ran?.ExitCode, ["timedOut"] = ran?.TimedOut ?? false,
            ["ms"] = ran?.Ms, ["retried"] = retried,
            ["counts"] = counts is { } c ? new JsonObject { ["total"] = c.Total, ["passed"] = c.Passed, ["failed"] = c.Failed } : null,
            ["failed"] = new JsonArray([.. failed.Select(x => (JsonNode)x)]),
            ["github"] = posted, ["summary"] = line, ["pick"] = pick,
        };
        if (!passed) result["output"] = ran!.Output.Length > 4000 ? ran.Output[^4000..] : ran.Output;
        return result;
    }

    /// <summary>The run a pick (contract <c>test-pick</c>) asks for: level 3 the full suite; else the targeted classes (and the
    /// related ones at level 2) and the C# cases the graph reached, by class. A frontend case the graph reached can't run in
    /// <c>dotnet test</c>: listed as not run. Nothing picked: nothing runs.</summary>
    public static Plan PlanFor(JsonObject pick)
    {
        var level = (int?)pick["level"] ?? 3;
        var share = (double?)pick["counts"]?["share"];
        if (level >= 3)
        {
            var rule = pick["rules"]?.AsArray().OfType<JsonObject>().FirstOrDefault();
            var why = rule is null ? "the pick asks for the full suite" : $"the full suite: {(string?)rule["why"] ?? (string?)rule["rule"]}";
            return new Plan("all", null, [], why, 3, 1.0, []);
        }
        // D609: what runs is read once, in TestPick.Runs, which the PR review's "Tests to run" reads too.
        var runs = TestPick.Runs(pick);
        var classes = runs.Classes;
        var notRun = runs.NotRun;
        // D606: a pick with blind spots (lines Stangent couldn't place) that still reaches no test says nothing about the change:
        // its own uncertainty never skips a test (D584 (4)), so the full suite runs.
        if (runs.BlindAll)
            return new Plan("all", null, [], "Stangent couldn't place every changed line (a blind spot) and picked no test, so the full suite runs", 3, 1.0, notRun);
        if (runs.Run == "none")
            return new Plan("none", null, [], notRun.Count == 0 ? "the change reaches no test" : "the change reaches no C# test (frontend tests aren't run here)", level, 0, notRun);
        // A nested class: the runner writes Outer+Inner, the graph Outer.Inner; both spellings, so either matches.
        var filter = string.Join("|", classes.SelectMany(c => c.Contains('+') ? new[] { c, c.Replace('+', '.') } : [c]).Distinct(O)
            .Select(c => "FullyQualifiedName~" + Escape(c) + "."));
        if (filter.Length > MaxFilterChars)
            return new Plan("all", null, [.. classes], $"the full suite: {classes.Count} classes picked, too many to name in one filter", level, 1.0, notRun);
        return new Plan("some", filter, [.. classes], $"{classes.Count} class(es) the code map says the change reaches (level {level})", level, share, notRun);
    }

    static string Escape(string s) => FilterRx().Replace(s, m => "\\" + m.Value);

    public sealed record TestCounts(int Total, int Passed, int Failed);

    /// <summary>The run's counts and failing tests: from the TRX files in <paramref name="trxDir"/> when the runner wrote any,
    /// else from its printed output (a runner without the TRX logger).</summary>
    public static (TestCounts? Counts, List<string> Failed) Results(string trxDir, string output)
    {
        var files = Directory.Exists(trxDir) ? Directory.GetFiles(trxDir, "*.trx", SearchOption.AllDirectories) : [];
        if (files.Length == 0) return (Counts(output), FailedNames(output));
        var cases = new List<TestCaseResult>();
        foreach (var f in files)
        {
            try { cases.AddRange(TestReports.ParseTrx(File.ReadAllText(f))); }
            catch (System.Xml.XmlException) { }
        }
        return (new TestCounts(cases.Count, cases.Count(c => c.Status == "passed"), cases.Count(c => c.Status is "failed" or "timeout")),
            [.. cases.Where(c => c.Status is "failed" or "timeout").Select(c => c.Name).Distinct(O)]);
    }

    /// <summary>The counts `dotnet test` prints at the end, summed over its projects ("Failed: 2, Passed: 40, Skipped: 0, Total: 42";
    /// newer: "total: 42 … failed: 2 … succeeded: 40").</summary>
    public static TestCounts? Counts(string output)
    {
        int total = 0, passed = 0, failed = 0;
        var any = false;
        foreach (Match m in VstestCountsRx().Matches(output))
        {
            any = true;
            failed += int.Parse(m.Groups["f"].Value, CultureInfo.InvariantCulture);
            passed += int.Parse(m.Groups["p"].Value, CultureInfo.InvariantCulture);
            total += int.Parse(m.Groups["t"].Value, CultureInfo.InvariantCulture);
        }
        if (any) return new TestCounts(total, passed, failed);
        // Microsoft.Testing.Platform's run summary, once for the whole run ("total: 3 / failed: 2 / succeeded: 1"): the last one.
        var mtp = MtpCountsRx().Matches(output).LastOrDefault();
        return mtp is null ? null : new TestCounts(int.Parse(mtp.Groups["t"].Value, CultureInfo.InvariantCulture),
            int.Parse(mtp.Groups["p"].Value, CultureInfo.InvariantCulture), int.Parse(mtp.Groups["f"].Value, CultureInfo.InvariantCulture));
    }

    /// <summary>True when the repo's <c>global.json</c> runs <c>dotnet test</c> on Microsoft.Testing.Platform.</summary>
    public static bool UsesTestingPlatform(string root)
    {
        var file = Path.Combine(root, "global.json");
        if (!File.Exists(file)) return false;
        try
        {
            var runner = (string?)JsonNode.Parse(File.ReadAllText(file), documentOptions: new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true })?["test"]?["runner"];
            return string.Equals(runner, "Microsoft.Testing.Platform", StringComparison.OrdinalIgnoreCase);
        }
        catch (System.Text.Json.JsonException) { return false; }
    }

    /// <summary>The build failed before any test ran: MSBuild's "Build FAILED." or an "error CS1002:"-style line.</summary>
    internal static bool BuildFailed(string output) => output.Contains("Build FAILED", StringComparison.Ordinal) || BuildErrorRx().IsMatch(output);

    /// <summary>The failing tests' names `dotnet test` prints ("  Failed Ns.Fixture.Test [12 ms]"; Microsoft.Testing.Platform:
    /// "failed Ns.Fixture.Test (12ms)"), in order, once each.</summary>
    public static List<string> FailedNames(string output) =>
        [.. FailedRx().Matches(output).Concat(MtpFailedRx().Matches(output)).Select(m => m.Groups[1].Value).Distinct(O)];

    static string Minutes(long ms) => ms >= 60_000 ? $"{ms / 60_000}m{ms / 1000 % 60:00}s" : $"{ms / 1000}s";
    static string Short(string sha) => sha.Length > 10 ? sha[..10] : sha;
    static string Clip(string s) => s.Length > 200 ? s[..200] + "…" : s;
    public static string Quote(string s) => OperatingSystem.IsWindows() ? "\"" + s.Replace("\"", "\\\"") + "\"" : "'" + s.Replace("'", "'\\''") + "'";

    [GeneratedRegex(@"[\\()&|=!~]")]
    private static partial Regex FilterRx();
    [GeneratedRegex(@"Failed:\s*(?<f>\d+),\s*Passed:\s*(?<p>\d+),\s*Skipped:\s*\d+,\s*Total:\s*(?<t>\d+)")]
    private static partial Regex VstestCountsRx();
    [GeneratedRegex(@"^\s+Failed\s+([^\s\[]+)\s*\[", RegexOptions.Multiline)]
    private static partial Regex FailedRx();
    [GeneratedRegex(@"^[ \t]*failed[ \t]+(\S.*?)[ \t]+\(\d[^)]*\)[ \t]*\r?$", RegexOptions.Multiline)]
    private static partial Regex MtpFailedRx();
    [GeneratedRegex(@"^\s*total:\s*(?<t>\d+)\s*\r?\n\s*failed:\s*(?<f>\d+)\s*\r?\n\s*succeeded:\s*(?<p>\d+)", RegexOptions.Multiline)]
    private static partial Regex MtpCountsRx();
    [GeneratedRegex(@": error [A-Z]+\d+:")]
    private static partial Regex BuildErrorRx();
}

/// <summary>D584 (1): one line on the run's page (GitHub's job summary), printed when there is none.</summary>
public static class CiSummary
{
    /// <summary>The line on the run's page, and in Actions also as an annotation (<paramref name="level"/> notice, warning or
    /// error): the job summary shows only to a signed-in viewer, and a failed job's page otherwise says just "Process
    /// completed with exit code 1" (D606, the fork trial's run pages).</summary>
    public static string Write(string line, string level = "notice", Func<string, string?>? env = null, TextWriter? stdout = null)
    {
        env ??= Environment.GetEnvironmentVariable;
        var path = env("GITHUB_STEP_SUMMARY");
        if (path is { Length: > 0 }) File.AppendAllText(path, line + "\n");
        else Console.Error.WriteLine("stangent: " + line);
        if (env("GITHUB_ACTIONS") == "true")
            (stdout ?? Console.Out).WriteLine($"::{level} title=Stangent::{Escape(line)}");
        return line;
    }

    /// <summary>GitHub's escaping for a workflow command's message.</summary>
    static string Escape(string s) => s.Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A");
}

/// <summary>D584 (3): a fault that passes by itself (the network, GitHub or the AI service busy) against a real error.</summary>
public static partial class Transient
{
    public static bool Is(string text) => Rx().IsMatch(text);
    public static string What(string text) => Rx().Match(text) is { Success: true } m ? m.Value.Trim() : "";
    /// <summary>GitHub said it was busy (so it did nothing): HTTP 5xx, 429, a rate limit.</summary>
    public static bool IsBusy(string text) => BusyRx().IsMatch(text);
    [GeneratedRegex(@"(HTTP 5\d\d|HTTP 429|rate limit|secondary rate)", RegexOptions.IgnoreCase)]
    private static partial Regex BusyRx();

    /// <summary>A restore that couldn't reach a package feed: the only passing fault a test run is retried for.</summary>
    public static bool IsRestore(string text) => RestoreRx().IsMatch(text);
    public static string WhatRestore(string text) => RestoreRx().Match(text) is { Success: true } m ? m.Value.Trim() : "";

    [GeneratedRegex(@"(Unable to load the service index|NU1301|NU1801|error NU1\d{3}: .*(timed out|Connection|resolve|503|502))", RegexOptions.IgnoreCase)]
    private static partial Regex RestoreRx();

    [GeneratedRegex(@"(HTTP 5\d\d|HTTP 429|rate limit|secondary rate|overloaded|\b529\b|timed out|timeout|took longer than|ECONNRESET|ETIMEDOUT|Connection reset|Could not resolve host|Name or service not known|Temporary failure in name resolution|Unable to load the service index|NU1301|NU1801|Service Unavailable|Bad Gateway|Gateway Time-?out)", RegexOptions.IgnoreCase)]
    private static partial Regex Rx();
}

/// <summary>D584 (3): GitHub's API with one more try on a passing fault; a refusal (404, 401, 403, 422) is never retried.</summary>
public sealed class RetryingGitHubApi(IGitHubApi inner, TimeSpan? wait = null, Action<string>? log = null) : IGitHubApi
{
    public int Retries { get; private set; }

    public JsonNode Get(string path) => Once(() => inner.Get(path), write: false);
    public JsonNode Send(string method, string path, JsonObject body) => Once(() => inner.Send(method, path, body), write: true);

    /// <summary>A write is tried again only on GitHub's own "busy" answer (HTTP 5xx, 429, a rate limit): after a timeout it
    /// may already have been made, and again would post twice (fresh check).</summary>
    JsonNode Once(Func<JsonNode> call, bool write)
    {
        try { return call(); }
        catch (StangentException e) when (e.Code == "github_failed" && Transient.Is(e.Message) && (!write || Transient.IsBusy(e.Message)))
        {
            Retries++;
            log?.Invoke($"GitHub: a passing fault ({Transient.What(e.Message)}); trying once more");
            Thread.Sleep(wait ?? TimeSpan.FromSeconds(10));
            return call();
        }
    }
}

/// <summary>One comment of Stangent's on a PR's conversation, found by its hidden mark and edited in place (D579), only the
/// posting account's own (D585).</summary>
public static class CiComment
{
    /// <summary>The posting account's comment holding <paramref name="mark"/>, or null.</summary>
    public static JsonObject? Find(IGitHubApi api, string repo, int number, string mark, string? me) =>
        PrPost.All(api, $"repos/{repo}/issues/{number}/comments").FirstOrDefault(c =>
            ((string?)c["body"] ?? "").Contains(mark, StringComparison.Ordinal)
            && (me is null || string.Equals((string?)c["user"]?["login"], me, StringComparison.OrdinalIgnoreCase)));

    /// <summary>D610: the commit a tests line (<see cref="CiTests.Mark"/>) says failed, "Tests failed on `abc1234`", or null when
    /// it says passed, nothing ran, or isn't a tests line. The line is edited by every run with something to say, so it is the
    /// PR's latest tests result.</summary>
    public static string? FailedOn(string? body)
    {
        if (body is null || !body.Contains(CiTests.Mark, StringComparison.Ordinal)) return null;
        var m = Regex.Match(body, @"Tests failed on `([^`]*)`");
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <param name="onlyEdit">Edit one already there, else post nothing (a passing run with no failing line to update).</param>
    public static JsonObject? Upsert(IGitHubApi api, string repo, int number, string mark, string body, string? me, bool onlyEdit = false)
    {
        var mine = Find(api, repo, number, mark, me);
        if (mine is null)
        {
            if (onlyEdit) return null;
            var made = api.Send("POST", $"repos/{repo}/issues/{number}/comments", new JsonObject { ["body"] = body });
            return new JsonObject { ["comment"] = "posted", ["url"] = (string?)made["html_url"] };
        }
        if (((string?)mine["body"] ?? "").Replace("\r\n", "\n", StringComparison.Ordinal) == body)
            return new JsonObject { ["comment"] = "unchanged", ["url"] = (string?)mine["html_url"] };
        api.Send("PATCH", $"repos/{repo}/issues/comments/{(long)mine["id"]!}", new JsonObject { ["body"] = body });
        return new JsonObject { ["comment"] = "edited", ["url"] = (string?)mine["html_url"] };
    }
}
