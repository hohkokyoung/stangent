using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Stangent.Tickets.Skills;

/// <summary>
/// D704 (2), (3): whether a pinned pack is still current, by code, free. Each pin is read against its own files upstream,
/// never the whole repo: a repo that moved 146 commits can hold a pack unchanged since June. Nothing is ever updated here;
/// an update is <c>stangent skills add &lt;id&gt; --update</c>, read and committed by a developer, because an update can carry
/// new instructions.
/// </summary>
public static partial class SkillUpstream
{
    /// <summary>What the source says about one pin: its repo archived, the pin's date, its files' last change, and how many
    /// commits changed them after the pin. <see cref="Error"/> when it couldn't be read.</summary>
    public sealed record Read(string? Error, bool Archived = false, DateTimeOffset? PinnedAt = null, DateTimeOffset? LastChanged = null, int ChangedSince = 0);

    /// <summary>Where the source is read from: GitHub's API in use, a fake in tests.</summary>
    public interface ISource { Read Of(string repo, string commit, string path); }

    /// <summary>D704 (1): a pack whose own files haven't changed for this long is flagged, unless a person keeps it knowingly.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(365);

    /// <summary>One pin judged: <c>current</c>, <c>changed</c>, <c>old</c>, <c>kept</c> (old, kept knowingly), <c>archived</c>,
    /// or <c>unreachable</c>; what to say; whether a person should look.</summary>
    public static JsonObject Judge(string id, string commit, Read read, DateTimeOffset now, string? kept)
    {
        string status, says;
        if (read.Error is { } error) { status = "unreachable"; says = $"couldn't check upstream ({error}); nothing is assumed"; }
        else if (read.Archived)
        {
            status = kept is null ? "archived" : "kept";
            says = kept is null ? "its repo is archived upstream, so it gets no more fixes: find a replacement, or keep it knowingly with a `- kept: <why>` line in its PINNED.md"
                : $"its repo is archived upstream; kept knowingly: {kept}";
        }
        else if (read.ChangedSince > 0)
        {
            status = "changed";
            // D433, D704 (3): `skills add --update` copies the allow-list's pin, so a change upstream reaches a repo only after
            // someone reads it and moves the pin in Stangent's allow-list (SkillPacks.AllowList).
            says = $"{read.ChangedSince} upstream commit(s) changed its files since the pin ({Day(read.PinnedAt)}): not copied until someone reads them and moves the pin in Stangent's allow-list; then `stangent skills add {id} --update` brings them, for a developer to read and commit";
        }
        else if (read.LastChanged is { } last && now - last > MaxAge)
        {
            status = kept is null ? "old" : "kept";
            says = kept is null
                ? $"its files last changed {Day(last)}, over 12 months ago (D704): look for a newer pack, or keep it knowingly with a `- kept: <why>` line in its PINNED.md"
                : $"its files last changed {Day(last)}, over 12 months ago; kept knowingly: {kept}";
        }
        else { status = "current"; says = $"current: its files haven't changed upstream since the pin{(read.LastChanged is { } l ? $" (last changed {Day(l)})" : "")}"; }
        return new JsonObject
        {
            ["pack"] = id, ["commit"] = commit.Length > 7 ? commit[..7] : commit, ["status"] = status, ["says"] = says,
            ["attention"] = status is "changed" or "old" or "archived",
        };
    }

    static string Day(DateTimeOffset? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "an unknown date";

    /// <summary>
    /// Every pinned copy in the repo (<c>PINNED.md</c> under <c>.claude/skills/</c>) judged against its source, and whether the
    /// allow-list now pins a newer commit than the copy (a free note: <c>skills add --update</c> brings it).
    /// </summary>
    public static JsonArray Copies(string root, ISource source, DateTimeOffset now)
    {
        var result = new JsonArray();
        var dir = Path.Combine(root, ProjectInstructions.SkillsDir);
        if (!Directory.Exists(dir)) return result;
        foreach (var pin in Directory.EnumerateFiles(dir, SkillPacks.PinFile, SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var text = File.ReadAllText(pin);
            string? Field(string name) => Regex.Match(text, $@"^- {name}: (.+)$", RegexOptions.Multiline) is { Success: true } m ? m.Groups[1].Value.Trim() : null;
            if (Field("repo") is not { } repo || Field("commit") is not { } commit || Field("path") is not { } path) continue;
            var folder = Path.GetRelativePath(root, Path.GetDirectoryName(pin)!).Replace('\\', '/');
            var listed = SkillPacks.AllowList.FirstOrDefault(p => p.Repo == repo && p.Path == path);
            var id = listed?.Id ?? Path.GetFileName(Path.GetDirectoryName(pin)!);
            var skill = listed is null ? id : listed.Stage == "" ? listed.Id : SkillPacks.DesignSkill;
            var judged = Judge(skill, commit, source.Of(repo, commit, path), now, Field("kept"));
            judged["copy"] = folder;
            if (listed is not null && listed.Commit != commit)
            {
                // The pin has moved already: the step is the developer's update, whatever upstream did since.
                judged["allowList"] = $"the allow-list now pins {listed.Commit[..7]}: `stangent skills add {skill} --update`";
                judged["says"] = $"the allow-list now pins {listed.Commit[..7]}, newer than this copy's {commit[..Math.Min(7, commit.Length)]}: `stangent skills add {skill} --update` brings it, for a developer to read and commit";
                judged["attention"] = true;
            }
            result.Add(judged);
        }
        return result;
    }

    /// <summary>Every allow-listed pack judged at the allow-list's own pin, for <c>skills packs</c>.</summary>
    public static Dictionary<string, JsonObject> AllowList(ISource source, DateTimeOffset now) =>
        SkillPacks.AllowList.ToDictionary(p => p.Id, p => Judge(p.Stage == "" ? p.Id : SkillPacks.DesignSkill, p.Commit, source.Of(p.Repo, p.Commit, p.Path), now, null), StringComparer.Ordinal);

    /// <summary>
    /// GitHub's API, three reads a pin: the repo (archived?), the pinned commit (its date), and the commits that touched the
    /// pack's path on the default branch (newest first). A token in <c>GITHUB_TOKEN</c> or <c>GH_TOKEN</c> is sent when set
    /// (CI has one), for GitHub's higher limit; Stangent never stores one.
    /// </summary>
    public sealed partial class GitHub : ISource, IDisposable
    {
        readonly HttpClient http;
        readonly Dictionary<string, JsonObject?> repos = new(StringComparer.Ordinal);

        public GitHub(HttpMessageHandler? handler = null)
        {
            http = new HttpClient(handler ?? new SocketsHttpHandler()) { BaseAddress = new Uri("https://api.github.com/"), Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("stangent", "1"));
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            if ((Environment.GetEnvironmentVariable("GITHUB_TOKEN") ?? Environment.GetEnvironmentVariable("GH_TOKEN")) is { Length: > 0 } token)
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        public void Dispose() => http.Dispose();

        public Read Of(string repo, string commit, string path)
        {
            if (RepoRx().Match(repo) is not { Success: true } m) return new Read("not a GitHub repo, so it can't be checked here");
            var slug = $"{m.Groups[1].Value}/{m.Groups[2].Value}";
            try
            {
                if (!repos.TryGetValue(slug, out var info)) repos[slug] = info = Get($"repos/{slug}") as JsonObject;
                if (info is null) return new Read("the repo isn't there any more");
                if ((bool?)info["archived"] == true) return new Read(null, Archived: true);
                var pinned = Get($"repos/{slug}/commits/{commit}") as JsonObject;
                if (pinned is null) return new Read($"the pinned commit {commit[..Math.Min(7, commit.Length)]} isn't there any more");
                var pinnedAt = Date(pinned);
                var touched = (Get($"repos/{slug}/commits?path={Uri.EscapeDataString(path)}&per_page=100") as JsonArray ?? []).OfType<JsonObject>().ToList();
                if (touched.Count == 0) return new Read($"`{path}` isn't on the default branch any more");
                var since = touched.Count(c => (string?)c["sha"] != commit && Date(c) > pinnedAt);
                return new Read(null, PinnedAt: pinnedAt, LastChanged: Date(touched[0]), ChangedSince: since);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException) { return new Read(e.Message); }
        }

        JsonNode? Get(string url)
        {
            using var response = http.GetAsync(url).GetAwaiter().GetResult();
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"GitHub answered {(int)response.StatusCode}{((int)response.StatusCode is 403 or 429 ? ", likely its hourly limit of 60 calls without a token: set GITHUB_TOKEN or GH_TOKEN" : "")}");
            return JsonNode.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
        }

        static DateTimeOffset? Date(JsonObject commit) =>
            DateTimeOffset.TryParse((string?)commit["commit"]?["committer"]?["date"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;

        [GeneratedRegex(@"^https://github\.com/([^/]+)/([^/]+?)(\.git)?/?$")]
        private static partial Regex RepoRx();
    }
}
