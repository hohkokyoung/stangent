using System.Text.Json.Nodes;
using Stangent.Core;

namespace Stangent.Dashboard;

/// <summary>
/// D784, D795: the projects whose dashboard was opened on this machine, and switching between them. Each project gets a server of its
/// own, on its own port, in this one process: every request a page makes goes to its own project's, so an answer given in one tab can't
/// land in the project another tab shows. The list (<c>~/.stangent/projects.json</c>) holds folders only and stays on this machine.
/// </summary>
public sealed class DashboardProjects(Func<string, DashboardProjects, Task<DashboardServer>> start, string? listFile = null) : IAsyncDisposable
{
    /// <summary>Another file for the list, for a test or a shared machine.</summary>
    public const string FileVariable = "STANGENT_PROJECTS";

    readonly string file = listFile ?? (Environment.GetEnvironmentVariable(FileVariable) is { Length: > 0 } f ? f
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".stangent", "projects.json"));
    readonly SemaphoreSlim gate = new(1, 1);
    readonly Dictionary<string, DashboardServer> servers = new(StringComparer.Ordinal);

    static string Clean(string root) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

    /// <summary>The server this command was started for: it is in the list from now on.</summary>
    public void Started(string root, DashboardServer server)
    {
        servers[Clean(root)] = server;
        Remember(root);
    }

    /// <summary>The list as it was left; one that can't be read is empty, as it only remembers.</summary>
    List<string> Listed()
    {
        try
        {
            return File.Exists(file) && JsonNode.Parse(File.ReadAllText(file))?["projects"] is JsonArray list
                ? [.. list.Select(p => p is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).OfType<string>().Distinct(StringComparer.Ordinal)] : [];
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or IOException or UnauthorizedAccessException or InvalidOperationException) { return []; }
    }

    void Remember(string root)
    {
        var path = Clean(root);
        var list = Listed();
        if (list.Contains(path)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            var temp = $"{file}.{Environment.ProcessId}.tmp";
            File.WriteAllText(temp, new JsonObject { ["projects"] = new JsonArray([.. list.Append(path).Select(p => (JsonNode)p)]) }.ToJsonString());
            File.Move(temp, file, overwrite: true);
        }
        // A home that can't be written to: the dashboard works, and only this list stays as it was.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.Error.WriteLine($"warning: {file} wasn't written, so the dashboard's project list won't have {path}: {e.Message}"); }
    }

    static bool Is(string root) => File.Exists(Path.Combine(root, StangentRepo.ConfigFile));

    /// <summary>Those still on this machine, by name; two of one name are told apart by the folder they are in.</summary>
    public JsonObject List(string current)
    {
        var here = Clean(current);
        var all = Listed().Append(here).Distinct(StringComparer.Ordinal).Where(p => p == here || Is(p)).Select(p => (Path: p, Name: DashboardServer.ProjectName(p))).ToList();
        return new JsonObject
        {
            ["projects"] = new JsonArray([.. all.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Path, StringComparer.Ordinal).Select(p => (JsonNode)new JsonObject
            {
                ["path"] = p.Path, ["current"] = p.Path == here,
                ["name"] = all.Count(x => x.Name == p.Name) == 1 ? p.Name : $"{p.Name} ({Path.GetFileName(Path.GetDirectoryName(p.Path))})",
            })]),
        };
    }

    /// <summary>The address a listed project answers at, its server started when it isn't running. Only one in the list: a page can't name any folder.</summary>
    public async Task<JsonObject> OpenAsync(string? path)
    {
        var root = string.IsNullOrWhiteSpace(path) ? "" : Clean(path);
        await gate.WaitAsync();
        try
        {
            if (!servers.TryGetValue(root, out var server))
            {
                if (!Listed().Contains(root)) throw new StangentException("not_found", "That project isn't in the list: run `stangent dashboard` in its folder once.", ExitCodes.NotFound);
                if (!Is(root)) throw new StangentException("not_found", $"{root} is gone, or isn't set up for Stangent any more.", ExitCodes.NotFound);
                servers[root] = server = await start(root, this);
            }
            return new JsonObject { ["url"] = server.Url.ToString() };
        }
        finally { gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var s in servers.Values) await s.DisposeAsync();
        servers.Clear();
        gate.Dispose();
    }
}
