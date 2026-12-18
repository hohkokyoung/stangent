using System.Security.Cryptography;
using System.Text;
using Stangent.Dashboard;
using Stangent.Spec.Fsd;

namespace Stangent.Core.Tests;

/// <summary>D815, D816: GitHub's push webhook and where a ticket's change is, by branch.</summary>
public sealed class GitHubWebhookTests : IDisposable
{
    const string Secret = "0123456789abcdef0123456789abcdef";
    readonly TempRepo repo = new("version: 1\n");
    readonly List<TempRepo> others = [];

    public GitHubWebhookTests()
    {
        Git(Root, "init", "-q", "-b", "main");
        Put("src/app.ts", "export const a = 1;\n");
        Commit("app");
    }

    public void Dispose()
    {
        repo.Dispose();
        foreach (var o in others) o.Dispose();
    }

    string Root => repo.Root;
    StangentRepo Repo => StangentRepo.Discover(Root);

    static string Git(string cwd, params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        return output.Trim();
    }

    void Commit(string message, string? cwd = null)
    {
        Git(cwd ?? Root, "add", "-A");
        Git(cwd ?? Root, "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "--allow-empty", "-m", message);
    }

    void Put(string path, string text)
    {
        var full = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    static string Sign(string secret, byte[] body) => "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body));

    static byte[] Push(string branch) => Encoding.UTF8.GetBytes($"{{\"ref\":\"refs/heads/{branch}\",\"after\":\"abc\"}}");

    // ---- the signature ----

    [Fact]
    public void Only_a_message_signed_with_the_saved_secret_is_read()
    {
        var body = Push("main");
        Assert.True(GitHubWebhook.Signed(Secret, Sign(Secret, body), body));
        Assert.False(GitHubWebhook.Signed(Secret, Sign("another secret, long enough", body), body));
        Assert.False(GitHubWebhook.Signed(Secret, Sign(Secret, body), Push("uat")));   // the body changed on the way
        Assert.False(GitHubWebhook.Signed(Secret, null, body));
        Assert.False(GitHubWebhook.Signed(Secret, "sha1=" + Sign(Secret, body)[7..], body));
        Assert.False(GitHubWebhook.Signed(Secret, "sha256=not-hex", body));
    }

    [Fact]
    public void No_secret_or_a_wrong_signature_is_refused_before_the_message_is_read()
    {
        var body = Push("main");
        Assert.Equal(503, GitHubWebhook.Handle(Root, null, "push", Sign(Secret, body), body).Status);
        var wrong = GitHubWebhook.Handle(Root, Secret, "push", Sign("another secret, long enough", body), body);
        Assert.Equal((401, 0), (wrong.Status, wrong.Fetch.Count));
    }

    // ---- what a message does ----

    [Fact]
    public void A_push_to_an_environments_branch_fetches_it_and_anything_else_does_nothing()
    {
        GitHubWebhook.Answer Send(string ev, byte[] body) => GitHubWebhook.Handle(Root, Secret, ev, Sign(Secret, body), body);
        var main = Send("push", Push("main"));
        Assert.Equal(202, main.Status);
        Assert.Equal(["main"], main.Fetch);
        Assert.Equal(["uat"], Send("push", Push("uat")).Fetch);           // release.environments' default
        var feature = Send("push", Push("feature/PROJ-12"));
        Assert.Equal((200, 0), (feature.Status, feature.Fetch.Count));
        Assert.Contains("isn't an environment's branch", feature.Message);
        Assert.Equal((200, "pong"), (Send("ping", "{}"u8.ToArray()).Status, Send("ping", "{}"u8.ToArray()).Message));
        Assert.Empty(Send("issues", Push("main")).Fetch);
        Assert.Empty(Send("push", Encoding.UTF8.GetBytes("{\"ref\":\"refs/tags/v1\"}")).Fetch);
        Assert.Equal(400, Send("push", Encoding.UTF8.GetBytes("payload=%7B%7D")).Status);
    }

    [Fact]
    public async Task The_listener_answers_only_POST_github_and_says_a_signed_push_was_taken()
    {
        await using var hook = await GitHubWebhook.StartAsync(Root, 0, () => Secret, TextWriter.Null, TestContext.Current.CancellationToken);
        using var http = new HttpClient();
        var body = Push("main");
        using var request = new HttpRequestMessage(HttpMethod.Post, hook.Url) { Content = new ByteArrayContent(body) };
        request.Headers.Add("X-GitHub-Event", "push");
        request.Headers.Add("X-Hub-Signature-256", Sign(Secret, body));
        Assert.Equal(202, (int)(await http.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(404, (int)(await http.GetAsync(new Uri(hook.Url, "/"), TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(404, (int)(await http.PostAsync(new Uri(hook.Url, "/api/save/shop"), new StringContent("{}"), TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal("/github", hook.Url.AbsolutePath);
    }

    // ---- where a ticket is ----

    [Fact]
    public void A_ticket_is_in_each_environment_whose_branch_holds_a_commit_naming_it()
    {
        Git(Root, "branch", "uat");
        Put("src/app.ts", "export const a = 2;\n");
        Commit("PROJ-12: reset by email");
        Git(Root, "switch", "-q", "uat");
        Commit("PROJ-120 another ticket");
        var where = Environments.Where(Root, Environments.Of(Repo), "PROJ-12");
        Assert.Equal(["uat main"], [string.Join(' ', where.Select(w => (string)w!["branch"]!))]);   // no dev branch: left out
        Assert.Equal([false, true], where.Select(w => (bool)w!["on"]!));                         // PROJ-120 isn't PROJ-12
        Assert.Equal(["uat", "prod"], where.Select(w => (string)w!["env"]!));
        Assert.Equal(Git(Root, "rev-parse", "main"), (string?)where[1]!["commit"]);
        Assert.Equal([true, false], Environments.Where(Root, Environments.Of(Repo), "PROJ-120").Select(w => (bool)w!["on"]!));
    }

    [Fact]
    public void A_fetch_brings_the_remotes_branch_and_it_comes_before_the_local_one()
    {
        var remote = new TempRepo();
        others.Add(remote);
        Git(remote.Root, "init", "-q", "--bare", "-b", "main");
        Git(Root, "remote", "add", "origin", remote.Root);
        Git(Root, "push", "-q", "origin", "main");
        Assert.Equal(["main"], Environments.Fetch(Root, ["main", "uat"]));   // the remote has no uat: the others still come
        Assert.Equal("origin/main", Environments.RefOf(Root, "main"));
        Assert.Equal("origin/main", ProdCode.Find(Repo).Ref);

        var clone = new TempRepo();
        others.Add(clone);
        Git(clone.Root, "clone", "-q", remote.Root, "c");
        var other = Path.Combine(clone.Root, "c");
        File.WriteAllText(Path.Combine(other, "b.ts"), "b\n");
        Commit("PROJ-7 from another machine", other);
        Git(other, "push", "-q", "origin", "main");
        Assert.False((bool)Environments.Where(Root, Environments.Of(Repo), "PROJ-7").Single()!["on"]!);
        Environments.Fetch(Root, ["main"]);
        Assert.True((bool)Environments.Where(Root, Environments.Of(Repo), "PROJ-7").Single()!["on"]!);
    }

    // ---- settings ----

    [Fact]
    public void Environments_name_their_branches_and_never_prod()
    {
        File.WriteAllText(Path.Combine(Root, "stangent.yaml"), "version: 1\nrelease: { prod: live, environments: { staging: develop } }\n");
        Assert.Equal(["staging develop", "prod live"], Environments.Of(Repo).Select(e => $"{e.Name} {e.Branch}"));
        File.WriteAllText(Path.Combine(Root, "stangent.yaml"), "version: 1\nrelease: { environments: { prod: main } }\n");
        Assert.Contains("release.prod", Assert.Throws<StangentException>(() => StangentRepo.Discover(Root)).Message);
        File.WriteAllText(Path.Combine(Root, "stangent.yaml"), "version: 1\nrelease: { environments: { uat: '--upload-pack=x' } }\n");
        Assert.Equal("invalid_config", Assert.Throws<StangentException>(() => StangentRepo.Discover(Root)).Code);
    }

    [Fact]
    public void The_secret_belongs_to_the_project_by_its_remote_else_its_folder()
    {
        Assert.Equal(Path.GetFullPath(Root), GitHubWebhook.Account(Root));
        Git(Root, "remote", "add", "origin", "https://github.com/acme/shop.git");
        Assert.Equal("https://github.com/acme/shop", GitHubWebhook.Account(Root));
    }
}
