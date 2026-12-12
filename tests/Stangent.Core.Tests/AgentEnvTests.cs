using System.Diagnostics;

namespace Stangent.Core.Tests;

/// <summary>G.1, D686: an agent that builds and runs code gets only the variables HEAD's code reads by name.</summary>
public class AgentEnvTests
{
    [Fact]
    public void Names_come_from_what_HEADs_code_and_build_files_read_never_from_the_agents_own_edits()
    {
        using var temp = new TempRepo();
        Write(temp.Root, "src/Db.cs", "var url = Environment.GetEnvironmentVariable(\"TEST_DB_URL\");\n");
        Write(temp.Root, "web/api.ts", "const a = process.env.API_BASE; const b = process.env['FEATURE_X'];\n");
        Write(temp.Root, "tools/run.py", "import os\nk = os.environ.get('PY_SETTING')\n");
        Write(temp.Root, "src/App.csproj", "<Project><PropertyGroup><Feed>$(MY_FEED_URL)</Feed></PropertyGroup></Project>\n");
        Write(temp.Root, "src/appsettings.json", "{ \"ConnectionStrings\": { \"Default\": \"x\" }, \"Logging\": [ { \"Level\": 1 } ] }\n");
        Write(temp.Root, "package.json", "{ \"scripts\": { \"test\": \"vitest --reporter $REPORTER\" } }\n");
        Commit(temp.Root);
        // What an agent writes during its run: never committed, so never read.
        Write(temp.Root, "tests/Planted.cs", "Environment.GetEnvironmentVariable(\"YOUTRACK_TOKEN\");\n");

        var scan = AgentEnv.Read(temp.Root);

        var names = scan.Named.Select(f => f.Name).ToList();
        Assert.Subset(new HashSet<string> { "TEST_DB_URL", "API_BASE", "FEATURE_X", "PY_SETTING", "MY_FEED_URL",
            "ConnectionStrings__Default", "Logging__0__Level", "REPORTER" }, names.ToHashSet());
        Assert.DoesNotContain("YOUTRACK_TOKEN", names);
        Assert.Equal("src/Db.cs:1", scan.Named.Single(f => f.Name == "TEST_DB_URL").Where);
        Assert.Empty(scan.Unnamed);
        Assert.True(scan.GitAnswered);
    }

    [Fact]
    public void Reads_it_cant_name_are_listed_with_their_line()
    {
        using var temp = new TempRepo();
        Write(temp.Root, "src/Cfg.cs", "var all = Environment.GetEnvironmentVariables();\nvar one = Environment.GetEnvironmentVariable(prefix + \"_URL\");\n");
        Write(temp.Root, "web/x.ts", "const v = process.env[name];\n");
        Commit(temp.Root);

        var scan = AgentEnv.Read(temp.Root);

        Assert.Equal(["src/Cfg.cs:1", "src/Cfg.cs:2", "web/x.ts:1"], scan.Unnamed);
    }

    [Fact]
    public void The_limits_pass_found_names_settings_basics_and_the_login_and_hide_the_login_from_commands()
    {
        using var temp = new TempRepo("version: 1\nagents:\n  env: [EXTRA_ONE]\n");
        Write(temp.Root, "src/Db.cs", "Environment.GetEnvironmentVariable(\"TEST_DB_URL\");\n");
        Commit(temp.Root);

        var env = AgentEnv.Limits(StangentRepo.Discover(temp.Root));

        var names = env["names"]!.AsArray().Select(n => (string)n!).ToList();
        Assert.Contains("TEST_DB_URL", names);
        Assert.Contains("EXTRA_ONE", names);
        Assert.Contains("PATH", names);
        Assert.Contains("ANTHROPIC_API_KEY", names);
        Assert.DoesNotContain("AWS_SECRET_ACCESS_KEY", names);
        Assert.Contains("ANTHROPIC_API_KEY", env["hiddenFromCommands"]!.AsArray().Select(n => (string)n!));
    }

    static void Write(string root, string rel, string text)
    {
        var path = Path.Combine(root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    static void Commit(string root)
    {
        Git(root, "init", "-q");
        Git(root, "add", "-A");
        Git(root, "-c", "user.name=t", "-c", "user.email=t@example.invalid", "commit", "-q", "-m", "fixture");
    }

    static void Git(string root, params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', args)}: {p.StandardError.ReadToEnd()}");
    }

    // D686: the report's section, from the driver's record: each name with why it was given.
    [Fact]
    public void The_report_says_why_each_variable_was_passed_and_warns_when_the_login_had_no_sandbox()
    {
        var dir = Directory.CreateTempSubdirectory("agent-env-").FullName;
        try
        {
            var record = Path.Combine(dir, AgentEnv.RecordFile);
            File.WriteAllText(record, """
                {"passed":["ANTHROPIC_API_KEY","DB_URL","PATH","MY_FLAG"],"readByCode":[{"name":"DB_URL","where":"src/Db.cs:4"}],
                 "fromSettings":["MY_FLAG"],"hidden":["ANTHROPIC_API_KEY"],"unnamedReads":2,"sandbox":false}
                """);

            var section = AgentEnv.ReportSection(record)!;

            Assert.Contains("4 environment variable(s)", section);
            Assert.Contains("- `DB_URL`: the code reads it at `src/Db.cs:4`", section);
            Assert.Contains("- `MY_FLAG`: named in stangent.yaml `agents.env`", section);
            Assert.Contains("- `PATH`: a build basic", section);
            Assert.Contains("- `ANTHROPIC_API_KEY`: Claude's login: this run had no sandbox, so its commands could read it", section);
            Assert.Contains("reads 2 variable(s) by a name built at run time", section);
            Assert.Null(AgentEnv.ReportSection(Path.Combine(dir, "none.json")));
        }
        finally { Directory.Delete(dir, true); }
    }
}
