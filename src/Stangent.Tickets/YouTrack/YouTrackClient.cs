using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Tickets.Secrets;

namespace Stangent.Tickets.YouTrack;

/// <summary>
/// A YouTrack site (D642): <c>tickets.site</c> as written (<c>acme.youtrack.cloud</c>, or
/// <c>https://yt.example.com/youtrack</c> for a self-hosted one), its REST base and its origin. HTTPS only; plain HTTP
/// only for <c>localhost</c>, so a token never crosses the network in the clear.
/// </summary>
public sealed record YouTrackSite(Uri Base)
{
    public const string KeychainService = "stangent.youtrack";

    /// <summary>Scheme, host and port: the only place the token and attachment downloads go.</summary>
    public string Origin => Base.GetLeftPart(UriPartial.Authority);

    /// <summary>The keychain account the token is kept under: the site's address, so two sites keep two tokens.</summary>
    public string Account => Base.ToString().TrimEnd('/');

    public static YouTrackSite Parse(string? site)
    {
        if (string.IsNullOrWhiteSpace(site))
            throw new StangentException("no_youtrack_site", "Set tickets.site in stangent.yaml to the YouTrack address (e.g. acme.youtrack.cloud), or give `youtrack login` --site.", ExitCodes.Usage);
        var text = site.Trim();
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Query.Length > 0 || uri.Fragment.Length > 0 || uri.UserInfo.Length > 0)
            throw new StangentException("bad_youtrack_site", $"tickets.site '{site}' isn't a YouTrack address (e.g. acme.youtrack.cloud).", ExitCodes.Usage);
        // Only the literal localhost name and loopback addresses (Uri.IsLoopback also takes the name "loopback").
        var local = uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || (uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 && IPAddress.TryParse(uri.DnsSafeHost, out var ip) && IPAddress.IsLoopback(ip));
        if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && local))
            throw new StangentException("untrusted_endpoint", $"tickets.site '{site}' must use https (plain http only for localhost): the token would cross the network in the clear.", ExitCodes.Usage);
        return new YouTrackSite(new Uri(uri.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/"));
    }

    /// <summary>An address under the REST API: <c>{base}api/{path}</c>.</summary>
    public Uri Api(string pathAndQuery) => new(Base, "api/" + pathAndQuery.TrimStart('/'));

    /// <summary>An attachment's URL as YouTrack gives it (relative to the origin, with the site's own path in it), made
    /// absolute. One on another origin is refused: the token goes only to the site.</summary>
    public Uri File(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https")
            return absolute.GetLeftPart(UriPartial.Authority).Equals(Origin, StringComparison.OrdinalIgnoreCase) ? absolute
                : throw new StangentException("untrusted_endpoint", $"An attachment URL points outside {Origin}; it wasn't fetched.");
        if (!url.StartsWith('/') || url.StartsWith("//", StringComparison.Ordinal))
            throw new StangentException("youtrack_unexpected_output", $"Attachment URL '{url}' isn't a path on {Origin}.");
        return new Uri(Origin + url);
    }
}

/// <summary>The REST calls Stangent makes to YouTrack (D642), each under the person's own permanent token. JSON in, JSON
/// out; a refusal names its HTTP status and what to do.</summary>
public interface IYouTrackApi : IDisposable
{
    YouTrackSite Site { get; }
    Task<JsonNode> GetAsync(string pathAndQuery, CancellationToken ct = default);
    Task<JsonNode?> PostAsync(string pathAndQuery, JsonObject body, CancellationToken ct = default);
    Task<SavedFile> DownloadAsync(string url, string destination, CancellationToken ct = default);
}

public sealed class YouTrackClient : IYouTrackApi
{
    readonly HttpClient http;
    public YouTrackSite Site { get; }

    public YouTrackClient(YouTrackSite site, string token, HttpMessageHandler? handler = null, TimeSpan? timeout = null)
    {
        Site = site;
        if (token.Length == 0 || token.Any(char.IsWhiteSpace) || token.Any(char.IsControl))
            throw new StangentException("youtrack_bad_token", "The YouTrack token is empty or has spaces or line breaks in it; copy it again.", ExitCodes.Usage);
        // Redirects aren't followed: one could carry the token to another host.
        http = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = timeout ?? TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    /// <summary>The token from the keychain, or an error saying how to sign in.</summary>
    public static YouTrackClient Open(YouTrackSite site, ISecretStore secrets) =>
        new(site, secrets.Get(YouTrackSite.KeychainService, site.Account)
            ?? throw new StangentException("youtrack_not_signed_in", $"No YouTrack token for {site.Account}: run `stangent youtrack login --site {site.Account}`.", ExitCodes.Usage));

    /// <summary>A read that times out or gets a 5xx is tried once more (as Jira's reads are, D85).</summary>
    public async Task<JsonNode> GetAsync(string pathAndQuery, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var response = await http.GetAsync(Site.Api(pathAndQuery), ct);
                if ((int)response.StatusCode >= 500 && attempt == 1) continue;
                return await Read(response, pathAndQuery, ct) ?? throw new StangentException("youtrack_unexpected_output", $"GET {Path(pathAndQuery)} returned no JSON.");
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested && attempt == 1) { }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new StangentException("youtrack_timeout", $"YouTrack didn't answer GET {Path(pathAndQuery)} in time, twice.");
            }
            catch (HttpRequestException e) when (attempt == 1 && e.StatusCode is null) { }
            catch (HttpRequestException e)
            {
                throw new StangentException("youtrack_unreachable", $"Couldn't reach {Site.Origin} for GET {Path(pathAndQuery)}, twice: {e.Message}");
            }
        }
    }

    /// <summary>A write is sent once, never retried: a second try could post the comment twice.</summary>
    public async Task<JsonNode?> PostAsync(string pathAndQuery, JsonObject body, CancellationToken ct = default)
    {
        using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        HttpResponseMessage response;
        try { response = await http.PostAsync(Site.Api(pathAndQuery), content, ct); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new StangentException("youtrack_timeout", $"YouTrack didn't answer POST {Path(pathAndQuery)} in time. It may have done it anyway: check the ticket before trying again.");
        }
        catch (HttpRequestException e)
        {
            throw new StangentException("youtrack_unreachable", $"Couldn't finish POST {Path(pathAndQuery)} on {Site.Origin}: {e.Message}. It may have done it anyway: check the ticket before trying again.");
        }
        using (response) return await Read(response, pathAndQuery, ct);
    }

    public async Task<SavedFile> DownloadAsync(string url, string destination, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Site.File(url));
        request.Headers.Accept.Clear();
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode) await Read(response, "files", ct);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(destination))!);
        await System.IO.File.WriteAllBytesAsync(destination, bytes, ct);
        return new SavedFile(destination, bytes.LongLength, Trackers.Hash(bytes));
    }

    static string Path(string pathAndQuery) => "/api/" + pathAndQuery.TrimStart('/').Split('?')[0];

    async Task<JsonNode?> Read(HttpResponseMessage response, string pathAndQuery, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct);
        if (response.IsSuccessStatusCode)
        {
            if (text.Length == 0) return null;
            try { return JsonNode.Parse(text); }
            catch (System.Text.Json.JsonException)
            {
                throw new StangentException("youtrack_unexpected_output", $"{Path(pathAndQuery)} answered with something that isn't JSON; is {Site.Account} a YouTrack site?");
            }
        }
        var said = Said(text);
        throw response.StatusCode switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new StangentException("youtrack_auth",
                $"YouTrack refused {Path(pathAndQuery)} ({(int)response.StatusCode}{said}): the token is wrong, expired or lacks access; run `stangent youtrack login --site {Site.Account}`.", ExitCodes.Usage),
            HttpStatusCode.NotFound => new StangentException("not_found", $"YouTrack has no {Path(pathAndQuery)} (404{said}).", ExitCodes.NotFound),
            _ when (int)response.StatusCode is >= 300 and < 400 => new StangentException("youtrack_redirect",
                $"YouTrack redirected {Path(pathAndQuery)} ({(int)response.StatusCode}); check tickets.site (redirects aren't followed, so the token stays on the site)."),
            _ => new StangentException("youtrack_http", $"YouTrack answered {Path(pathAndQuery)} with {(int)response.StatusCode}{said}."),
        };
    }

    /// <summary>YouTrack's own error words (<c>error_description</c>), cut short.</summary>
    static string Said(string body)
    {
        try
        {
            if (JsonNode.Parse(body) is JsonObject o && ((string?)o["error_description"] ?? (string?)o["error"]) is { Length: > 0 } words)
                return ": " + (words.Length > 300 ? words[..300] + "…" : words);
        }
        catch (System.Text.Json.JsonException) { }
        return "";
    }

    public void Dispose() => http.Dispose();
}
