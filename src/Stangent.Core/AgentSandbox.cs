using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace Stangent.Core;

/// <summary>
/// Claude Code's sandbox for the agents that build and run code (G.1): no network at all (D684), Claude's login hidden from
/// the commands they run (D686), and writes kept off what a planted test mustn't touch (D687). Where the sandbox can't start,
/// the agent runs without it and the run says so (D685). Probed 2026-12-12: in this sandbox a deny beats an allow inside it,
/// so protection is a list of denied paths, never "deny the checkout, allow its test folders".
/// </summary>
public static class AgentSandbox
{
    /// <summary>Files that change how a build or a test run behaves when they appear beside a project or above it.</summary>
    public static readonly string[] BuildControlNames =
    [
        "Directory.Build.props", "Directory.Build.targets", "Directory.Build.rsp", "Directory.Packages.props", "global.json",
        "NuGet.config", "nuget.config", "NuGet.Config", ".npmrc", ".yarnrc", ".yarnrc.yml",
    ];

    static readonly string[] ProjectFiles = [".csproj", ".fsproj", ".vbproj", ".sln", ".slnx"];
    static readonly string[] JsProjectFiles = ["package.json"];

    /// <summary>Folders and files at a repo's root that control tools: never written by a command an agent runs.</summary>
    public static readonly string[] ToolControl = [".git", ".claude", ".mcp.json", ".github", ".vscode", ".idea", StangentRepo.ConfigFile];

    /// <summary>Whether Claude Code's sandbox can run on this machine, and if not, why and how to fix it (D685).</summary>
    public static (bool Available, string? Why) Availability()
    {
        if (Environment.GetEnvironmentVariable("STANGENT_SANDBOX_UNAVAILABLE") is { Length: > 0 } forced)
            return (false, forced);   // tests, and a person checking what the warning looks like
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return (false, "no sandbox on native Windows: the agent's builds and tests run with this machine's network and every environment variable Stangent passes. Run Stangent inside WSL2 to have one.");
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return File.Exists("/usr/bin/sandbox-exec") ? (true, null)
                : (false, "no sandbox: /usr/bin/sandbox-exec is missing, so the agent's builds and tests run with this machine's network.");
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            var missing = new[] { "bwrap", "socat" }.Where(t => !OnPath(t)).ToList();
            return missing.Count == 0 ? (true, null)
                : (false, $"no sandbox: {string.Join(" and ", missing)} not installed, so the agent's builds and tests run with this machine's network. Install bubblewrap and socat to have one.");
        }
        return (false, "no sandbox on this system: the agent's builds and tests run with this machine's network.");
    }

    /// <summary>Test runners the sandbox breaks, and why (D684 (4), measured 2026-12-12 on Sonarr and Kavita): while one is
    /// listed, an agent whose targets use it runs without the sandbox and says so (D685), as on a machine without one.</summary>
    public static readonly IReadOnlyDictionary<string, string> BrokenRunners = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["dotnet"] = "no sandbox for .NET yet: its build and test tools talk between their own processes over a pipe in the temp " +
            "folder and a localhost socket, which the sandbox blocks (D684 (4)), so the agent's builds and tests run with this " +
            "machine's network.",
    };

    /// <summary>The <c>sandbox</c> block of an agent's limits: whether it's on, why not, and the settings the driver merges
    /// into Claude Code's <c>--settings</c>. <paramref name="denyWrite"/> are absolute paths; <paramref name="runners"/> are
    /// the runners of the targets the agent builds and tests (<c>dotnet</c>, <c>npm</c>, …).</summary>
    public static JsonObject Limits(IEnumerable<string> denyWrite, IEnumerable<string>? runners = null)
    {
        var (available, why) = Availability();
        // A runner the sandbox breaks is named first, even where the machine has none: installing the sandbox's tools
        // wouldn't help that run, so the machine's reason would mislead (found on CI's Linux runner, which has no socat).
        if ((runners ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
                .Select(r => BrokenRunners.GetValueOrDefault(r)).FirstOrDefault(w => w is not null) is { } broken)
            (available, why) = (false, broken);
        var result = new JsonObject { ["available"] = available };
        if (!available) { result["why"] = why; return result; }
        result["settings"] = new JsonObject
        {
            ["sandbox"] = new JsonObject
            {
                ["enabled"] = true,
                // Found unavailable by Claude Code although checked here: stop rather than run unprotected unannounced.
                ["failIfUnavailable"] = true,
                ["allowUnsandboxedCommands"] = false,
                ["network"] = new JsonObject { ["allowedDomains"] = new JsonArray(), ["strictAllowlist"] = true },
                ["filesystem"] = new JsonObject { ["denyWrite"] = new JsonArray([.. denyWrite.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(p => (JsonNode)p)]) },
                ["credentials"] = new JsonObject
                {
                    ["envVars"] = new JsonArray([.. AgentEnv.ClaudeLogin.Select(n => (JsonNode)new JsonObject { ["name"] = n, ["mode"] = "deny" })]),
                },
            },
        };
        return result;
    }

    /// <summary>What a command run inside a worktree of the agent's own (fixer, test writer) may not write there.</summary>
    public static IEnumerable<string> WorktreeDenies(string worktree) => ToolControl.Select(t => Path.Combine(worktree, t));

    /// <summary>What a command the reproducer runs in the developer's own checkout may not write (D687): the folders and files
    /// that control tools, every file with uncommitted work (changed or new), every build file git tracks, and the
    /// build-control names beside each project and in every folder above one, whether or not they exist yet.</summary>
    public static IEnumerable<string> CheckoutDenies(string root)
    {
        var denies = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in ToolControl) denies.Add(Path.Combine(root, t));
        denies.Add(Path.Combine(root, ".stangent", "store"));
        foreach (var f in Git(root, "status", "--porcelain", "-z", "--untracked-files=all") is { } status ? Uncommitted(status) : [])
            denies.Add(Path.Combine(root, f));
        var tracked = Git(root, "ls-files", "-z")?.Split('\0', StringSplitOptions.RemoveEmptyEntries) ?? [];
        var projectDirs = new HashSet<string>(StringComparer.Ordinal) { "" };
        foreach (var f in tracked)
        {
            var name = f.Split('/')[^1];
            var isProject = ProjectFiles.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase)) || JsProjectFiles.Contains(name);
            if (isProject || name.EndsWith(".props", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".targets", StringComparison.OrdinalIgnoreCase)
                || name is "package-lock.json" or "yarn.lock" or "pnpm-lock.yaml" || BuildControlNames.Contains(name))
                denies.Add(Path.Combine(root, f));
            if (!isProject) continue;
            for (var dir = Path.GetDirectoryName(f)?.Replace('\\', '/') ?? ""; ; dir = Path.GetDirectoryName(dir)?.Replace('\\', '/') ?? "")
            {
                if (!projectDirs.Add(dir) && dir.Length > 0) break;
                if (dir.Length == 0) break;
            }
        }
        foreach (var dir in projectDirs)
            foreach (var n in BuildControlNames)
                denies.Add(Path.Combine(root, dir, n));
        return denies.Select(Path.GetFullPath);
    }

    /// <summary>Paths from <c>git status --porcelain -z</c>: changed, added and new files (a rename's new name).</summary>
    static IEnumerable<string> Uncommitted(string status)
    {
        var parts = status.Split('\0');
        for (var i = 0; i < parts.Length; i++)
        {
            var p = parts[i];
            if (p.Length < 4) continue;
            var code = p[..2];
            var path = p[3..];
            // Build output in a repo that doesn't ignore it isn't anyone's work, and the build must write it.
            // Stangent's own run data isn't a person's work either (the store is denied on its own).
            if (!path.Split('/').Any(seg => seg is "bin" or "obj" or "node_modules" or "TestResults" or "test-results")
                && !path.StartsWith(".stangent/", StringComparison.Ordinal)) yield return path;
            if (code.Contains('R') || code.Contains('C')) i++;   // the next entry is the old name
        }
    }

    static bool OnPath(string tool) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Any(d => d.Length > 0 && File.Exists(Path.Combine(d, tool)));

    static string? Git(string root, params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(psi)!;
            p.ErrorDataReceived += (_, _) => { };
            p.BeginErrorReadLine();
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode == 0 ? output : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or DirectoryNotFoundException)
        {
            return null;
        }
    }
}
