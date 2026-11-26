using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Tickets.Fix;
using Stangent.Tickets.Proof;

namespace Stangent.Core.Tests;

/// <summary>
/// D431: the repo's linters on the changed files, the base against the fix. A fake eslint reports one <c>no-var</c> error
/// per <c>var </c> in the text it is given on stdin, as the real one's JSON; a fake <c>dotnet format</c> reports one
/// whitespace change per tab. Nothing real is installed or run.
/// </summary>
public class StyleCheckTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-style-").FullName;
    string Checkout => Path.Combine(root, "repo");
    string Worktree => Path.Combine(root, "wt");
    string Work => Path.Combine(root, "work");
    string baseCommit = "";

    public StyleCheckTests()
    {
        Directory.CreateDirectory(Checkout);
        Directory.CreateDirectory(Worktree);
        Git("init", "-q");
    }

    public void Dispose() { try { Directory.Delete(root, recursive: true); } catch (IOException) { } }

    void Write(string dir, string rel, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, rel))!);
        File.WriteAllText(Path.Combine(dir, rel), text);
    }

    void Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = Checkout, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["GIT_AUTHOR_NAME"] = psi.Environment["GIT_COMMITTER_NAME"] = "Test";
        psi.Environment["GIT_AUTHOR_EMAIL"] = psi.Environment["GIT_COMMITTER_EMAIL"] = "test@example.invalid";
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
    }

    void Commit(params (string Rel, string Text)[] files)
    {
        foreach (var (rel, text) in files) Write(Checkout, rel, text);
        Git("add", "-A");
        Git("commit", "-q", "-m", "base");
        var psi = new ProcessStartInfo("git", "rev-parse HEAD") { WorkingDirectory = Checkout, RedirectStandardOutput = true };
        using var p = Process.Start(psi)!;
        baseCommit = p.StandardOutput.ReadToEnd().Trim();
        p.WaitForExit();
    }

    sealed class FakeLinters : ICommandRunner
    {
        public List<(string Command, string Cwd)> Runs { get; } = [];

        public Task<CommandResult> RunAsync(string command, string cwd, TimeSpan timeout, IReadOnlyDictionary<string, string>? env = null, CancellationToken ct = default)
        {
            Runs.Add((command, cwd));
            if (command.Contains("/eslint' --stdin", StringComparison.Ordinal))
            {
                var input = File.ReadAllText(Regex.Match(command, "< '([^']+)'").Groups[1].Value);
                var report = Regex.Match(command, "--output-file '([^']+)'").Groups[1].Value;
                var messages = new JsonArray();
                var lines = input.Split('\n');
                for (var i = 0; i < lines.Length; i++)
                    if (lines[i].Contains("var ", StringComparison.Ordinal))
                        messages.Add(new JsonObject { ["ruleId"] = "no-var", ["severity"] = 2, ["message"] = "Unexpected var, use let or const instead.", ["line"] = i + 1 });
                    else if (lines[i].Contains("debugger", StringComparison.Ordinal))
                        messages.Add(new JsonObject { ["ruleId"] = "no-debugger", ["severity"] = 1, ["message"] = "Unexpected 'debugger' statement.", ["line"] = i + 1 });
                File.WriteAllText(report, new JsonArray(new JsonObject { ["messages"] = messages }).ToJsonString());
                return Task.FromResult(new CommandResult(messages.Count > 0 ? 1 : 0, "", false, 1));
            }
            // D481: the formatter's fix mode (no --verify-no-changes) puts a leading tab right in the mirror's file.
            if (command.StartsWith("dotnet format whitespace", StringComparison.Ordinal) && !command.Contains("--verify-no-changes", StringComparison.Ordinal))
            {
                var mirror = Regex.Match(command, "whitespace '([^']+)'").Groups[1].Value;
                var path = Path.Combine(mirror, Regex.Match(command, "--include '([^']+)'").Groups[1].Value);
                File.WriteAllText(path, Regex.Replace(File.ReadAllText(path), "(?m)^\t", "    "));
                return Task.FromResult(new CommandResult(0, "", false, 1));
            }
            if (command.StartsWith("dotnet format whitespace", StringComparison.Ordinal))
            {
                var mirror = Regex.Match(command, "whitespace '([^']+)'").Groups[1].Value;
                var file = Regex.Match(command, "--include '([^']+)'").Groups[1].Value;
                var reports = Regex.Match(command, "--report '([^']+)'").Groups[1].Value;
                var changes = new JsonArray();
                var lines = File.ReadAllText(Path.Combine(mirror, file)).Split('\n');
                if (File.Exists(Path.Combine(mirror, ".editorconfig")))
                    for (var i = 0; i < lines.Length; i++)
                        if (lines[i].StartsWith('\t'))
                            changes.Add(new JsonObject { ["LineNumber"] = i + 1, ["DiagnosticId"] = "WHITESPACE", ["FormatDescription"] = "Fix whitespace formatting. Replace 1 characters with '\\s\\s\\s\\s'." });
                Directory.CreateDirectory(reports);
                File.WriteAllText(Path.Combine(reports, "format-report.json"), new JsonArray(new JsonObject { ["FileChanges"] = changes }).ToJsonString());
                return Task.FromResult(new CommandResult(changes.Count > 0 ? 2 : 0, "", false, 1));
            }
            return Task.FromResult(new CommandResult(127, "not found", false, 1));
        }

        public IRunningProcess Start(string command, string cwd, IReadOnlyDictionary<string, string>? env = null) => throw new NotSupportedException();
    }

    Task<StyleCheck.Outcome> Run(FakeLinters runner, params string[] files) =>
        StyleCheck.RunAsync(Checkout, Worktree, "", baseCommit, files, Work, runner, CancellationToken.None);

    [Fact]
    public async Task D431_only_problems_the_fix_added_fail_and_old_ones_and_warnings_dont()
    {
        Commit(("web/.eslintrc.json", "{}"), ("web/src/a.ts", "var old = 1;\nexport const a = old;\n"));
        Write(Checkout, "node_modules/.bin/eslint", "#!/bin/sh\n");   // installed at the root, as Sonarr's
        var runner = new FakeLinters();

        Write(Worktree, "web/src/a.ts", "var old = 1;\nexport const a = old;\ndebugger;\n");   // a warning only
        var kept = await Run(runner, "web/src/a.ts");
        Assert.Equal("passed", kept.Result);
        Assert.Contains("was there  web/src/a.ts:1  eslint no-var", kept.Output);
        Assert.Equal(Path.Combine(Checkout, "web"), runner.Runs[0].Cwd);   // linted from the checkout, beside its config

        Write(Worktree, "web/src/a.ts", "var old = 1;\nvar added = 2;\nexport const a = old + added;\n");
        var worse = await Run(runner, "web/src/a.ts");
        Assert.Equal("failed", worse.Result);
        Assert.StartsWith("1 problem(s) the fix added: web/src/a.ts:", worse.Summary);
        Assert.Contains("eslint no-var", worse.Summary);

        Write(Worktree, "web/src/new.ts", "var fresh = 1;\n");   // a new file: everything in it is the fix's
        Assert.Equal("failed", (await Run(runner, "web/src/new.ts")).Result);
    }

    [Fact]
    public async Task D431_a_configured_linter_that_isnt_installed_is_not_checked_and_no_config_is_skipped()
    {
        Commit(("web/.eslintrc.json", "{}"), ("web/src/a.ts", "export const a = 1;\n"), ("README.md", "x\n"));
        Write(Worktree, "web/src/a.ts", "export const a = 2;\n");
        Write(Worktree, "README.md", "y\n");
        var none = await Run(new FakeLinters(), "web/src/a.ts");
        Assert.Equal("not-checked", none.Result);
        Assert.Contains("no node_modules/.bin/eslint in the checkout", none.Summary);
        Assert.Equal("skipped", (await Run(new FakeLinters(), "README.md")).Result);
    }

    [Fact]
    public async Task D431_csharp_under_an_editorconfig_runs_dotnet_format_whitespace_on_a_mirror()
    {
        Commit((".editorconfig", "root = true\n"), ("Shop/Order.cs", "class Order\n{\n\tint a;\n}\n"));
        Write(Worktree, ".editorconfig", "root = true\n");
        Write(Worktree, "Shop/Order.cs", "class Order\n{\n\tint a;\n\tint b;\n}\n");
        var o = await Run(new FakeLinters(), "Shop/Order.cs");
        Assert.Equal("failed", o.Result);
        Assert.Contains("Shop/Order.cs:4 dotnet-format WHITESPACE", o.Summary);
        Assert.Contains("was there  Shop/Order.cs:3", o.Output);
    }

    // D481: the fix's own whitespace in a file the base had clean is put right by the formatter, not a fixer round.
    [Fact]
    public async Task D481_the_fixs_own_whitespace_in_a_clean_file_is_formatted_by_code_and_passes()
    {
        Commit((".editorconfig", "root = true\n"), ("Shop/Order.cs", "class Order\n{\n    int a;\n}\n"));
        Write(Worktree, ".editorconfig", "root = true\n");
        Write(Worktree, "Shop/Order.cs", "class Order\n{\n    int a;\n\tint b;\n}\n");
        var o = await Run(new FakeLinters(), "Shop/Order.cs");
        Assert.Equal("passed", o.Result);
        Assert.Contains("formatted by code (D481): Shop/Order.cs, 1 whitespace problem(s) the fix added", o.Output);
        Assert.Equal("class Order\n{\n    int a;\n    int b;\n}\n", File.ReadAllText(Path.Combine(Worktree, "Shop/Order.cs")));
    }
}
