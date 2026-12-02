using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Graph;

namespace Stangent.Tickets.Review;

/// <summary>
/// D565 (amending D564 (1)): the review's one map, of the base's tip (`main` as it is now). It lives in a detached checkout of
/// that tip kept outside the repo (<see cref="DirFor"/>), with its own code graph and flows; reused while the tip and the
/// settings stay, moved to the new tip when it moves (the graph build reads again only the projects that changed). A PR's
/// change is never put in it: the review lays the PR on top as a diff from its merge base. The repo's own
/// <c>.stangent/graph.sqlite</c> is never replaced.
/// </summary>
public static class PrMap
{
    /// <summary>Builds the code graph and the flows in <paramref name="checkout"/> (the CLI's: `graph build`, then `flows
    /// build`), leaving them in its <c>.stangent/graph.sqlite</c> and <c>specs/flows/</c>.</summary>
    public delegate CodeGraph Builder(StangentRepo checkout, TextWriter log);

    /// <summary>The map: its graph, the stangent root in the checkout (flows are read from there), the base ref and the
    /// commit it is of; <see cref="Built"/> when this call built it. Holds the maps folder's lock until disposed, so another
    /// review can't move the checkout while this one reads it.</summary>
    public sealed record Map(CodeGraph Graph, string Root, string Ref, string Commit, bool Built) : IDisposable
    {
        internal IDisposable? Lock { get; init; }
        public void Dispose() => Lock?.Dispose();
    }

    /// <summary>Settings a build reads that the tip may not track or the repo may have edited for this machine (bench clones
    /// keep <c>stangent.yaml</c> and <c>specs/areas.yaml</c> untracked; Sonarr's <c>global.json</c> is edited for the installed
    /// SDK), relative to the stangent root: the repo's copy when so, else the tip's, else none. A change to any of them builds
    /// the map again.</summary>
    public static readonly string[] Settings = [StangentRepo.ConfigFile, "global.json", "specs/areas.yaml"];

    /// <summary>Caches the build starts from when the checkout has none: the repo's own graph (only changed projects are then
    /// read again) and its enum facts (without them the build can't start from a graph at all).</summary>
    static readonly string[] Seeds = [".stangent/graph.sqlite", ".stangent/graph-enums.json"];

    const string Stamp = ".stangent/pr-map.json";

    /// <summary>The maps folder for a repo: under <paramref name="mapsRoot"/>, else <c>STANGENT_MAP_DIR</c>, else
    /// <c>~/.stangent/maps</c> (the telemetry folder's precedent), one per repo, named from its folder and a hash of its git
    /// folder so two clones never share one.</summary>
    public static string DirFor(string root, string? mapsRoot = null)
    {
        var parent = mapsRoot ?? (Environment.GetEnvironmentVariable("STANGENT_MAP_DIR") is { Length: > 0 } set ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".stangent", "maps"));
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(CommonDir(root))))[..12].ToLowerInvariant();
        var name = new string(Path.GetFileName(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)).Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '-').ToArray());
        return Path.Combine(Path.GetFullPath(parent), $"{name}-{hash}");
    }

    static string CommonDir(string dir) =>
        // Absolute as git resolves it, so one folder reached two ways (macOS's /var and /private/var) compares equal.
        Git.Run(dir, "rev-parse --path-format=absolute --git-common-dir")?.Trim() is { Length: > 0 } c ? c.TrimEnd('/', Path.DirectorySeparatorChar) : Path.GetFullPath(dir);

    /// <summary>The map at <paramref name="baseRef"/>'s tip: the one already there when it is of that commit with the same
    /// settings, else the checkout moved (or made) there and built. One review at a time per maps folder: another waits until
    /// the returned map is disposed.</summary>
    public static Map Ensure(StangentRepo repo, string baseRef, Builder build, TextWriter? log = null, string? dir = null)
    {
        log ??= TextWriter.Null;
        var root = repo.Root;
        if (baseRef.Length == 0 || baseRef.StartsWith('-') || baseRef.Contains(' ')
            || Git.Run(root, $"rev-parse --verify --quiet {baseRef}^{{commit}}")?.Trim() is not { Length: >= 40 } tip)
            throw new StangentException("usage", $"--base '{baseRef}' isn't a commit in this repo: give the branch the PR merges into (main, origin/main).", ExitCodes.Usage);

        dir = Path.GetFullPath(dir ?? DirFor(root));
        Directory.CreateDirectory(dir);
        var held = Lock(Path.Combine(dir, "lock"), log);
        try
        {
            var checkout = Path.Combine(dir, "checkout");
            // A stangent root below the git top (fresh check: `mono/app/`) is the same folder in the checkout.
            var prefix = Git.Run(root, "rev-parse --show-prefix")?.Trim().TrimEnd('/') ?? "";
            var mapRoot = prefix.Length == 0 ? checkout : Path.Combine(checkout, prefix);

            if (!IsCheckoutOf(checkout, root))
            {
                if (Directory.Exists(checkout)) Directory.Delete(checkout, recursive: true);
                Git.Run(root, "worktree prune");
                log.WriteLine($"stangent: making the review's map checkout of {baseRef} ({tip[..10]}) in {checkout}");
                if (Git.Run(root, $"worktree add --detach --force \"{checkout}\" {tip}") is null || !IsCheckoutOf(checkout, root))
                    throw new StangentException("map_failed", $"Couldn't make a checkout of {baseRef} for the review's map in {checkout} (`git worktree add`).", ExitCodes.Failed);
            }
            else if (Git.Head(checkout) != tip)
            {
                log.WriteLine($"stangent: moving the review's map to {baseRef} at {tip[..10]}");
                // Forced: files a build writes there (flows on a repo that commits them) and settings copied in are never kept.
                if (Git.Run(checkout, $"checkout --quiet --force --detach {tip}") is null || Git.Head(checkout) != tip)
                    throw new StangentException("map_failed", $"Couldn't move the review's map checkout ({checkout}) to {baseRef} at {tip[..10]}.", ExitCodes.Failed);
            }

            var settings = SyncSettings(root, mapRoot);
            Seed(root, mapRoot);
            var checkoutRepo = StangentRepo.Discover(mapRoot);
            var stampPath = Path.Combine(mapRoot, Stamp);
            if (GraphStore.Load(GraphStore.PathFor(checkoutRepo)) is { } kept && kept.Commit == tip
                && PrReview.FlowIndex.Load(mapRoot) is { Exists: true } flows && flows.Commit == tip
                && ReadStamp(stampPath) is { } stamp && (string?)stamp["commit"] == tip && (string?)stamp["settings"] == settings)
                return new Map(kept, mapRoot, baseRef, tip, Built: false) { Lock = held };

            log.WriteLine($"stangent: building the review's map of {baseRef} at {tip[..10]} (only what changed since the last one is read again)");
            if (File.Exists(stampPath)) File.Delete(stampPath);
            var graph = build(checkoutRepo, log);
            Directory.CreateDirectory(Path.GetDirectoryName(stampPath)!);
            File.WriteAllText(stampPath, new JsonObject { ["commit"] = tip, ["settings"] = settings }.ToJsonString());
            return new Map(graph, mapRoot, baseRef, tip, Built: true) { Lock = held };
        }
        catch
        {
            held.Dispose();
            throw;
        }
    }

    /// <summary>A git worktree whose git folder is this repo's (fresh check: a shared folder could hold another repo's).</summary>
    static bool IsCheckoutOf(string dir, string root) =>
        File.Exists(Path.Combine(dir, ".git")) && Git.Run(dir, "rev-parse --is-inside-work-tree")?.Trim() == "true" && CommonDir(dir) == CommonDir(root);

    /// <summary>Each of the <see cref="Settings"/> as the build should read it: the repo's copy when the tip doesn't track it or
    /// the repo edited it, else the tip's (put back if an earlier copy replaced it), else none. Returns a hash of what the
    /// checkout now holds, so a changed setting builds the map again.</summary>
    static string SyncSettings(string root, string mapRoot)
    {
        static HashSet<string> Names(string? z) => (z ?? "").Split('\0', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var tracked = Names(Git.Run(mapRoot, "-c core.quotePath=false ls-files -z"));
        var edited = Names(Git.Run(root, "-c core.quotePath=false diff --name-only -z --relative HEAD"));
        var hash = new StringBuilder();
        foreach (var rel in Settings)
        {
            var from = Path.Combine(root, rel);
            var to = Path.Combine(mapRoot, rel);
            if (File.Exists(from) && (!tracked.Contains(rel) || edited.Contains(rel)))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(from, to, overwrite: true);
            }
            else if (tracked.Contains(rel)) Git.Run(mapRoot, $"checkout --quiet HEAD -- \"{rel}\"");
            else if (File.Exists(to)) File.Delete(to);
            hash.Append(rel).Append('\t').Append(File.Exists(to) ? CanonicalJson.Hash(File.ReadAllText(to)) : "-").Append('\n');
        }
        return CanonicalJson.Hash(hash.ToString());
    }

    /// <summary>Copies in the <see cref="Seeds"/> the checkout lacks; links the repo's <c>node_modules</c> (frontend types)
    /// when the checkout has none.</summary>
    static void Seed(string root, string mapRoot)
    {
        foreach (var rel in Seeds)
        {
            var from = Path.Combine(root, rel);
            var to = Path.Combine(mapRoot, rel);
            if (!File.Exists(from) || File.Exists(to)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(from, to);
        }
        var modules = Path.Combine(root, "node_modules");
        var linked = Path.Combine(mapRoot, "node_modules");
        if (Directory.Exists(modules) && !Directory.Exists(linked) && !File.Exists(linked))
            try { Directory.CreateSymbolicLink(linked, modules); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    static JsonObject? ReadStamp(string path)
    {
        try { return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject : null; }
        catch (System.Text.Json.JsonException) { return null; }
    }

    /// <summary>An exclusive lock on <paramref name="path"/>, waiting (and saying so) while another review holds it.</summary>
    static FileStream Lock(string path, TextWriter log)
    {
        for (var waited = 0; ; waited++)
        {
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) when (waited < 3600)
            {
                if (waited == 0) log.WriteLine("stangent: another review is using the map; waiting");
                Thread.Sleep(1000);
            }
        }
    }
}
