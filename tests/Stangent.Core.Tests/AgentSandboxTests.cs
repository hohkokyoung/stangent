using System.Diagnostics;

namespace Stangent.Core.Tests;

/// <summary>G.1 (D684, D685, D687): the sandbox settings an agent that builds and runs code gets.</summary>
public class AgentSandboxTests
{
    [Fact]
    public void The_checkout_denies_cover_tool_control_uncommitted_work_build_files_and_build_control_names_not_test_folders()
    {
        using var temp = new TempRepo();
        Write(temp.Root, "src/App/App.csproj", "<Project/>");
        Write(temp.Root, "src/App/Price.cs", "class Price {}");
        Write(temp.Root, "tests/App.Tests/App.Tests.csproj", "<Project/>");
        Write(temp.Root, "web/package.json", "{}");
        Commit(temp.Root);
        Write(temp.Root, "src/App/Price.cs", "class Price { int changed; }");   // a person's uncommitted edit
        Write(temp.Root, "notes.txt", "mine");                                // a person's new file
        Write(temp.Root, "src/App/bin/App.dll", "built");                     // build output, not anyone's work

        var denies = AgentSandbox.CheckoutDenies(temp.Root).ToHashSet();

        string P(string rel) => Path.GetFullPath(Path.Combine(temp.Root, rel));
        foreach (var rel in new[] { ".git", ".claude", ".mcp.json", "stangent.yaml", "src/App/Price.cs", "notes.txt", "src/App/App.csproj",
                     "web/package.json", "Directory.Build.props", "src/Directory.Build.props", "src/App/Directory.Build.props",
                     "tests/App.Tests/Directory.Build.targets", "web/.npmrc", "global.json" })
            Assert.Contains(P(rel), denies);
        Assert.DoesNotContain(P("src/App/bin/App.dll"), denies);
        Assert.DoesNotContain(P("tests/App.Tests"), denies);
        Assert.DoesNotContain(P("tests"), denies);
    }

    [Fact]
    public void With_a_sandbox_the_settings_close_the_network_hide_the_login_and_carry_the_denies()
    {
        var (available, _) = AgentSandbox.Availability();
        if (!available) return;   // the other test covers a machine without one

        var limits = AgentSandbox.Limits(["/r/.git"]);

        var sandbox = limits["settings"]!["sandbox"]!;
        Assert.True((bool)sandbox["enabled"]!);
        Assert.True((bool)sandbox["failIfUnavailable"]!);
        Assert.False((bool)sandbox["allowUnsandboxedCommands"]!);
        Assert.Empty(sandbox["network"]!["allowedDomains"]!.AsArray());
        Assert.True((bool)sandbox["network"]!["strictAllowlist"]!);
        Assert.Equal(["/r/.git"], sandbox["filesystem"]!["denyWrite"]!.AsArray().Select(n => (string)n!));
        Assert.Contains("ANTHROPIC_API_KEY", sandbox["credentials"]!["envVars"]!.AsArray().Select(e => (string)e!["name"]!));
    }

    [Fact]
    public void Without_a_sandbox_the_limits_say_why_and_carry_no_settings()
    {
        Environment.SetEnvironmentVariable("STANGENT_SANDBOX_UNAVAILABLE", "no sandbox: test");
        try
        {
            var limits = AgentSandbox.Limits(["/r/.git"]);
            Assert.False((bool)limits["available"]!);
            Assert.Equal("no sandbox: test", (string?)limits["why"]);
            Assert.Null(limits["settings"]);
        }
        finally { Environment.SetEnvironmentVariable("STANGENT_SANDBOX_UNAVAILABLE", null); }
    }

    [Fact]
    public void A_dotnet_target_runs_without_the_sandbox_and_says_why_while_other_runners_keep_it()
    {
        // D684 (4): the sandbox breaks MSBuild's pipe and VSTest's localhost socket, so .NET runs as on a machine without one (D685).
        var dotnet = AgentSandbox.Limits(["/r/.git"], ["npm", "dotnet"]);
        Assert.False((bool)dotnet["available"]!);
        Assert.Contains(".NET", (string?)dotnet["why"]);
        Assert.Null(dotnet["settings"]);

        var (available, _) = AgentSandbox.Availability();
        if (!available) return;
        var npm = AgentSandbox.Limits(["/r/.git"], ["npm"]);
        Assert.True((bool)npm["available"]!);
        Assert.NotNull(npm["settings"]);
    }

    static void Write(string root, string rel, string text)
    {
        var path = Path.Combine(root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    static void Commit(string root)
    {
        foreach (var args in new[] { new[] { "init", "-q" }, ["add", "-A"], ["-c", "user.name=t", "-c", "user.email=t@example.invalid", "commit", "-q", "-m", "x"] })
        {
            var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            p.WaitForExit();
            if (p.ExitCode != 0) throw new InvalidOperationException(p.StandardError.ReadToEnd());
        }
    }
}
