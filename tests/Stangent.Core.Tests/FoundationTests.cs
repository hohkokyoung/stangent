using System.Text.Json.Nodes;
using Stangent.Core.Phases;
using Stangent.Core.Telemetry;

namespace Stangent.Core.Tests;

public class TelemetryTests
{
    static readonly DateTimeOffset Now = new(2026, 10, 18, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public void A_written_event_matches_the_telemetry_contract()
    {
        using var temp = new TempRepo();
        var writer = new TelemetryWriter(temp.Repo.TelemetryDir, SchemaRegistry.Embedded, new FixedTime(Now));
        var span = writer.Start("stangent.store.put");
        span.Attributes["stangent.command"] = "store put";
        span.Attributes["stangent.exit_code"] = 0;
        span.Attributes["stangent.artifact.count"] = 2;
        span.Attributes["gen_ai.usage.input_tokens"] = 1200;

        Assert.NotNull(writer.End(span, ok: true));

        var line = Assert.Single(File.ReadAllLines(Path.Combine(temp.Repo.TelemetryDir, "2026-10-18.jsonl")));
        Assert.Empty(SchemaRegistry.Embedded.Validate(TelemetryWriter.Schema, line));
        Assert.Equal("STATUS_CODE_OK", (string?)JsonNode.Parse(line)!["status"]!["code"]);
    }

    [Fact]
    public void A_command_with_a_hyphen_still_writes_its_event()
    {
        using var temp = new TempRepo();
        var writer = new TelemetryWriter(temp.Repo.TelemetryDir, SchemaRegistry.Embedded, new FixedTime(Now), new StringWriter());
        var span = writer.Start(TelemetryWriter.SpanName("graph screen-tests"));
        span.Attributes["stangent.command"] = "graph screen-tests";

        Assert.NotNull(writer.End(span, ok: true));
    }

    [Fact]
    public void An_event_carrying_anything_outside_the_contract_is_dropped()
    {
        using var temp = new TempRepo();
        var warnings = new StringWriter();
        var writer = new TelemetryWriter(temp.Repo.TelemetryDir, SchemaRegistry.Embedded, new FixedTime(Now), warnings);
        var span = writer.Start("stangent.store.put");
        span.Attributes["prompt"] = "public class SecretClientCode {}";

        Assert.Null(writer.End(span, ok: true));

        Assert.False(Directory.Exists(temp.Repo.TelemetryDir) && Directory.EnumerateFiles(temp.Repo.TelemetryDir).Any());
        Assert.Contains("dropped", warnings.ToString());
        Assert.DoesNotContain("SecretClientCode", warnings.ToString());
    }
}

public class RepoTests
{
    [Fact]
    public void YT_1_release_tickets_status_is_the_name_release_jira_status_still_read_and_tickets_wins()
    {
        using var fresh = new TempRepo();
        var written = File.ReadAllText(Path.Combine(fresh.Root, StangentRepo.ConfigFile));
        Assert.Contains("  tickets:\n    status: {}", written.Replace("\r\n", "\n"));
        Assert.DoesNotContain("  jira:", written);

        using var both = new TempRepo("version: 1\nrelease:\n  jira:\n    status:\n      uat: In UAT\n      main: Done\n" +
            "  tickets:\n    status:\n      main: Released\n");
        var status = both.Repo.Config.Release.TicketStatus;
        Assert.Equal("In UAT", status["uat"]);      // the old name alone: still read
        Assert.Equal("Released", status["main"]);   // both: release.tickets wins
    }

    [Fact]
    public void Init_is_safe_to_run_twice_and_never_overwrites_the_config()
    {
        using var temp = new TempRepo("version: 1\nai:\n  enabled: false\n");

        var (repo, created) = StangentRepo.Init(temp.Root);

        Assert.False(created);
        Assert.False(repo.Config.Ai.Enabled);
        var gitignore = File.ReadAllLines(Path.Combine(temp.Root, ".gitignore"));
        Assert.All(repo.GitIgnoreLines, line => Assert.Single(gitignore, line));
    }

    // D690 replaced the per-folder list this test named (graph.sqlite*, fsd-disprove/) with `.stangent/*` and the store let
    // back in, as the owner decided; the same files are checked through git itself, plus the folders the old list missed.
    [Fact]
    public void Init_ignores_everything_under_stangent_but_the_store_new_folders_included()
    {
        using var temp = new TempRepo();
        Git(temp.Root, "init", "-q");

        foreach (var path in new[] { ".stangent/graph.sqlite", ".stangent/fsd-disprove/b.json", ".stangent/calls/1/input.txt",
                     ".stangent/coverage.json", ".stangent/spec-ask/x", ".stangent/anything-new/x" })
            Assert.True(Ignored(temp.Root, path), path);
        Assert.False(Ignored(temp.Root, ".stangent/store/note/a.json"));
    }

    [Fact]
    public void A_store_deeper_inside_stangent_is_let_back_in_with_its_parents_and_nothing_beside_it()
    {
        Assert.Equal([".stangent/*", "!.stangent/a/", ".stangent/a/*", "!.stangent/a/b/"], GitIgnore.LinesFor("/r", "/r/.stangent/a/b"));
        Assert.Equal([".stangent/*"], GitIgnore.LinesFor("/r", "/r/records"));
        Assert.Equal("store_root_conflict", Assert.Throws<StangentException>(() => GitIgnore.LinesFor("/r", "/r/.stangent")).Code);
    }

    [Fact]
    public void Files_git_already_tracks_under_stangent_are_listed_never_removed()
    {
        using var temp = new TempRepo();
        Git(temp.Root, "init", "-q");
        Directory.CreateDirectory(Path.Combine(temp.Root, ".stangent", "calls", "1"));
        File.WriteAllText(Path.Combine(temp.Root, ".stangent", "calls", "1", "input.txt"), "a prompt");
        Directory.CreateDirectory(Path.Combine(temp.Root, ".stangent", "store", "note"));
        File.WriteAllText(Path.Combine(temp.Root, ".stangent", "store", "note", "a.json"), "{}");
        Git(temp.Root, "add", "-f", ".stangent");

        var tracked = GitIgnore.TrackedButIgnored(temp.Root);

        Assert.Equal([".stangent/calls/1/input.txt"], tracked);
        Assert.True(File.Exists(Path.Combine(temp.Root, ".stangent", "calls", "1", "input.txt")));
    }

    [Fact]
    public void Status_names_an_older_line_that_keeps_the_store_ignored_and_quotes_the_untrack_command()
    {
        using var temp = new TempRepo();
        Git(temp.Root, "init", "-q");
        File.WriteAllText(Path.Combine(temp.Root, ".gitignore"), ".stangent/\n");
        StangentRepo.Init(temp.Root);
        var dir = Path.Combine(temp.Root, ".stangent", "it's");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "x"), "run data");
        Git(temp.Root, "add", "-f", ".stangent");

        var status = GitIgnore.Status(temp.Repo);

        Assert.Equal(".gitignore:1:.stangent/", (string?)status["storeIgnored"]);
        Assert.Equal("git rm -r --cached -- '.stangent/it'\\''s'", (string?)status["fix"]);
        Assert.Empty(status["linesMissing"]!.AsArray());
    }

    static bool Ignored(string root, string path) => Git(root, "check-ignore", "-q", "--no-index", path) == 0;

    static int Git(string root, params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        p.WaitForExit();
        return p.ExitCode;
    }

    [Fact]
    public void Ai_steps_are_blocked_when_the_repo_switches_ai_off()
    {
        using var temp = new TempRepo("version: 1\nai:\n  enabled: false\n");
        var repo = StangentRepo.Discover(Path.Combine(temp.Root));

        var error = Assert.Throws<StangentException>(() => AiPolicy.EnsureAllowed(repo.Config, "draft requirements"));

        Assert.Equal("ai_disabled", error.Code);
        Assert.Equal(ExitCodes.AiDisabled, error.ExitCode);
        AiPolicy.EnsureAllowed(new StangentConfig(), "draft requirements");
    }

    [Fact]
    public void Discover_finds_the_config_from_a_subfolder_and_rejects_unknown_keys()
    {
        using var temp = new TempRepo();
        var sub = Directory.CreateDirectory(Path.Combine(temp.Root, "src", "deep")).FullName;
        Assert.Equal(temp.Root, StangentRepo.Discover(sub).Root);

        File.WriteAllText(Path.Combine(temp.Root, StangentRepo.ConfigFile), "version: 1\naii: {}\n");
        Assert.Equal("invalid_config", Assert.Throws<StangentException>(() => StangentRepo.Discover(sub)).Code);
    }
}

public class PhaseCheckTests
{
    const string Roadmap = """
        | Phase | Delivers | Consumes contracts from | Provides contracts | Status |
        |---|---|---|---|---|
        | **0. Foundation** | x | — | `store`, `artifact-base` | done |
        | **1. Code graph** | x | 0 | `code-graph` | done |
        """;

    [Fact]
    public void This_repos_phase_files_and_roadmap_agree()
    {
        var root = RepoRoot.Find();

        var report = PhaseCheck.Run(Path.Combine(root, "phases"), Path.Combine(root, "roadmap.md"));

        Assert.True(report["ok"]!.GetValue<bool>(), report.ToJsonString());
    }

    [Fact]
    public void A_phase_on_an_old_contract_version_is_flagged_until_marked_needs_review()
    {
        using var dir = new PhaseDir(Roadmap);
        dir.Phase("0-foundation", "phase: 0\nname: foundation\nstatus: done\nprovides: { store: 2, artifact-base: 1 }");
        dir.Phase("1-code-graph", "phase: 1\nname: code-graph\nstatus: done\nconsumes: { store: 1 }\nprovides: { code-graph: 1 }");

        var report = dir.Check();

        Assert.False(report["ok"]!.GetValue<bool>());
        var stale = report["phases"]![1]!["stale"]![0]!;
        Assert.Equal("store", (string?)stale["contract"]);
        Assert.Equal(2, (int)stale["current"]!);
        Assert.Contains(Problems(report), p => p.Contains("1-code-graph.md") && p.Contains("needs review"));

        dir.Phase("1-code-graph", "phase: 1\nname: code-graph\nstatus: needs review\nconsumes: { store: 1 }\nprovides: { code-graph: 1 }");
        dir.Roadmap(Roadmap.Replace("`code-graph` | done", "`code-graph` | needs review"));
        Assert.True(dir.Check()["ok"]!.GetValue<bool>(), dir.Check().ToJsonString());
    }

    [Fact]
    public void Typos_duplicates_and_roadmap_drift_are_problems()
    {
        using var dir = new PhaseDir(Roadmap);
        dir.Phase("0-foundation", "phase: 0\nname: foundation\nstatus: in progress\nprovides: { store: 1, artifact-base: 1 }");
        dir.Phase("1-code-graph", "phase: 1\nname: code-graph\nstatus: done\nconsumes: { stor: 1 }\nprovides: { store: 1 }");

        var problems = Problems(dir.Check());

        Assert.Contains(problems, p => p.Contains("'stor'"));
        Assert.Contains(problems, p => p.Contains("'store' is also provided"));
        Assert.Contains(problems, p => p.StartsWith("roadmap: phase 0 shows 'done'"));
    }

    static List<string> Problems(JsonObject report) => [.. report["problems"]!.AsArray().Select(p => (string)p!)];

    sealed class PhaseDir : IDisposable
    {
        readonly string root = Directory.CreateTempSubdirectory("stangent-phases-").FullName;

        public PhaseDir(string roadmap)
        {
            Directory.CreateDirectory(Path.Combine(root, "phases"));
            Roadmap(roadmap);
        }

        public void Roadmap(string text) => File.WriteAllText(Path.Combine(root, "roadmap.md"), text);

        public void Phase(string file, string frontMatter) =>
            File.WriteAllText(Path.Combine(root, "phases", file + ".md"), $"---\n{frontMatter}\n---\n\n# body\n");

        public JsonObject Check() => PhaseCheck.Run(Path.Combine(root, "phases"), Path.Combine(root, "roadmap.md"));

        public void Dispose() => Directory.Delete(root, recursive: true);
    }
}
