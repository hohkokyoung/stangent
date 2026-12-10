using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Tickets;
using Stangent.Tickets.Jira;
using Stangent.Tickets.Proof;
using Stangent.Tickets.Release;
using Stangent.Tickets.Review;

namespace Stangent.Core.Tests;

/// <summary>
/// Phase 7b layer 3 (D613, D621, D623–D625, D637): the code-host layer against a GitHub that answers from memory and a bare
/// remote that takes the pushes. Bar 3's parts by letter: (a) a release opens one MR with the release check, (b) a re-run edits
/// it, (c) a shared promotion, (d) a separate one, (e) `release status` reads passing and failing checks on the merge commit,
/// (f) one records MR updated in place, (g) Jira only after a passed deploy and the person's yes, an unreachable status
/// listed, (h) a hotfix on the target listed and its back-merge MR opened.
/// </summary>
public sealed partial class ReleaseHostTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-release-host-").FullName;
    readonly string remote = Directory.CreateTempSubdirectory("stangent-release-host-remote-").FullName;
    readonly Dictionary<string, string> sha = [];
    static readonly DateOnly Day = new(2026, 12, 7);
    static readonly FixedTime Clock = new(new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero));

    public void Dispose()
    {
        foreach (var dir in new[] { root, remote })
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    string Git(params string[] args) => GitIn(root, args);

    static string GitIn(string dir, params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, $"git {string.Join(' ', args)}: {p.StandardError.ReadToEnd()}");
        return output.Trim();
    }

    void Write(string rel, string text)
    {
        var path = Path.Combine(root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    string Commit(string name, string message)
    {
        Git("add", "-A");
        Git("commit", "-q", "-m", message);
        return sha[name] = Git("rev-parse", "HEAD");
    }

    /// <summary>main and uat start equal; uat gets a hotfix dev lacks (PROJ-30); dev has PROJ-1, PROJ-2, PROJ-3 and a commit
    /// whose message names no ticket but whose merged PR's title names PROJ-7.</summary>
    void Script(string mode)
    {
        Git("init", "-q", "-b", "main");
        Git("config", "user.name", "Dev");
        Git("config", "user.email", "dev@example.invalid");
        Git("config", "commit.gpgsign", "false");
        Write(".gitignore", ".stangent/\n");
        Write("stangent.yaml", $"version: 1\nci:\n  testCommand: sh test.sh\ntickets:\n  projects: [PROJ]\nrelease:\n  branches: {mode}\n" +
            "  services:\n    - name: shop\n      folders: [App]\n  jira:\n    status:\n      uat: In UAT\n      main: Done\n");
        Write("test.sh", "true\n");
        Write("App/Price.txt", "price = 10\n");
        Write("App/Notes.txt", "notes\n");
        Commit("base", "Initial shop");
        Git("branch", "uat");
        Git("checkout", "-q", "-b", "dev");
        Write("App/One.txt", "one\n");
        Commit("p1", "PROJ-1: feature one");
        Write("App/Two.txt", "two\n");
        Commit("p2", "PROJ-2: feature two");
        Write("App/Three.txt", "three\n");
        Commit("p3", "PROJ-3: feature three");
        Write("App/Seven.txt", "seven\n");
        Commit("p7", "Tidy the seventh file");
        Git("checkout", "-q", "uat");
        Write("App/Notes.txt", "notes, hotfixed\n");
        Commit("h30", "Hotfix PROJ-30: notes");
        Git("checkout", "-q", "dev");
        GitIn(remote, "init", "-q", "--bare");
        Git("remote", "add", "origin", remote);
        Git("push", "-q", "origin", "main", "uat", "dev");
    }

    StangentRepo Repo() => StangentRepo.Discover(root);

    static ReleaseBuild.Hooks Hooks() => new(new ShellRunner(), (_, _) => "## Stangent review\n\n(stubbed)\n", Clock);

    JsonObject Build(params string[] keys) =>
        ReleaseBuild.Start(Repo(), new ReleaseBuild.Options("uat", ReleasePlan.Run(Repo(), null, new ReleasePlan.Options(keys, "dev", "uat")), Date: Day), Hooks());

    string Remote(string branch) => GitIn(remote, "rev-parse", "--verify", "--quiet", "refs/heads/" + branch);

    /// <summary>A file on the remote's records branch, or null.</summary>
    string? OnRecords(string path)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = remote, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "show", $"refs/heads/{ReleaseRecords.Branch}:{path}" }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var text = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return p.ExitCode == 0 ? text : null;
    }

    [Fact]
    public void Bar_3_a_b_f_open_pushes_one_MR_with_the_check_a_rerun_edits_it_and_the_records_MR_is_updated_in_place()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        Assert.Equal("built", (string)Build("PROJ-1", "PROJ-2", "PROJ-3")["state"]!);
        var local = Path.Combine(root, "specs", "releases", "uat", "2026-12-07-local.json");
        Assert.True(File.Exists(local));

        // (a) one MR into uat, its description the release check, found again by its hidden key.
        var opened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        var pr = Assert.Single(gh.Pulls, p => (string)p["base"]!["ref"]! == "uat");
        Assert.Equal("release/2026-12-07", (string)pr["head"]!["ref"]!);
        Assert.Equal("uat", (string)pr["base"]!["ref"]!);
        Assert.Contains("# Release `release/2026-12-07` into `uat`", (string)pr["body"]!);
        Assert.Contains("<!-- stangent-release: release/2026-12-07 -> uat -->", (string)pr["body"]!);
        Assert.Equal("opened", (string)opened["mr"]!["state"]!);
        Assert.Equal(Remote("release/2026-12-07"), Git("rev-parse", "release/2026-12-07"));
        Assert.Equal(sha["h30"], Remote("uat"));
        Assert.Equal(sha["base"], Remote("main"));   // only release/… and stangent/releases are pushed (D618)

        // (f) the record takes the MR's number and goes to the standing records MR into the default branch, not the release MR.
        var path = $"specs/releases/uat/2026-12-07-{pr["number"]}.json";
        Assert.Equal(path, (string)opened["record"]!);
        var record = JsonNode.Parse(OnRecords(path)!)!.AsObject();
        Assert.Equal((int)pr["number"]!, (int)record["mr"]!["number"]!);
        Assert.Equal("2026-12-07T09:00:00Z", (string?)record["dates"]!["mrOpened"]);
        Assert.NotNull(OnRecords(Path.ChangeExtension(path, ".md")));
        Assert.False(File.Exists(local));   // the uncommitted copy is gone from the checkout once it's on the records branch
        var records = Assert.Single(gh.Pulls, p => (string)p["head"]!["ref"]! == ReleaseRecords.Branch);
        Assert.Equal("dev", (string)records["base"]!["ref"]!);
        Assert.Contains(path, (string)records["body"]!);
        Assert.Equal(2, gh.Pulls.Count);
        var recordsHead = Remote(ReleaseRecords.Branch);
        Assert.Equal(sha["p7"], GitIn(remote, "rev-parse", recordsHead + "^"));   // one commit on the default branch's tip

        // (b) the branch changes (a ticket dropped), and a re-run edits the same MR: never a second.
        ReleaseBuild.Drop(Repo(), "PROJ-2", "release/2026-12-07", "not approved", Hooks());
        var again = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/2026-12-07"), Clock);
        Assert.Equal("edited", (string)again["mr"]!["state"]!);
        Assert.Equal(2, gh.Pulls.Count);
        Assert.Contains("PROJ-2", (string)gh.Pulls[0]["body"]!);
        Assert.Contains("left out", (string)gh.Pulls[0]["body"]!);
        Assert.Equal(Remote("release/2026-12-07"), Git("rev-parse", "release/2026-12-07"));
        // The records MR is the same one, a new commit on its branch; the record keeps when the MR first opened.
        Assert.Equal(recordsHead, GitIn(remote, "rev-parse", Remote(ReleaseRecords.Branch) + "^"));
        Assert.Equal("2026-12-07T09:00:00Z", (string?)JsonNode.Parse(OnRecords(path)!)!["dates"]!["mrOpened"]);
        Assert.False((bool)JsonNode.Parse(OnRecords(path)!)!["tickets"]!.AsArray().First(t => (string)t!["key"]! == "PROJ-2")!["in"]!);

        // A push Stangent didn't make is never overwritten: someone pushed to the branch, the next open refuses.
        Git("push", "-q", "origin", $"{sha["p1"]}:refs/heads/release/2026-12-07", "--force");
        var refused = Assert.Throws<StangentException>(() => ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/2026-12-07"), Clock));
        Assert.Equal("push_refused", refused.Code);
    }

    [Fact]
    public void Bar_3_c_a_shared_promotion_opens_an_MR_into_prod_from_the_same_tested_branch()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        Build("PROJ-1");
        var uat = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        gh.Merge((int)uat["mr"]!["number"]!, "bob", "mergesha00000000000000000000000000000001");   // uat has it; then prod (story, step 10)
        var prod = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/2026-12-07", "main"), Clock);
        var into = Assert.Single(gh.Pulls, p => (string)p["base"]!["ref"]! == "main");
        Assert.Equal("release/2026-12-07", (string)into["head"]!["ref"]!);
        Assert.Contains("Same branch as tested on `uat`", (string)into["body"]!);
        Assert.Contains("<!-- stangent-release: release/2026-12-07 -> main -->", (string)into["body"]!);
        var record = JsonNode.Parse(OnRecords((string)prod["record"]!)!)!.AsObject();
        Assert.Equal("promotion", (string)record["kind"]!);
        Assert.Equal((string)uat["record"]!, (string?)record["promotes"]!["record"]);
        Assert.True((bool)record["promotes"]!["sameAsTested"]!);
        Assert.StartsWith("specs/releases/main/", (string)prod["record"]!);
    }

    [Fact]
    public void Bar_3_d_a_separate_promotion_opens_its_own_branch_into_prod_comparing_with_uat()
    {
        Script("separate");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        Build("PROJ-1", "PROJ-3");
        var uat = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        // The uat record now lives on the records branch only; the promotion finds it there.
        Assert.False(Directory.Exists(Path.Combine(root, "specs", "releases", "uat")) && Directory.GetFiles(Path.Combine(root, "specs", "releases", "uat")).Length > 0);
        var built = ReleaseBuild.Start(Repo(), new ReleaseBuild.Options("main", Promote: "release/uat-2026-12-07", Date: Day), Hooks());
        Assert.Equal("built", (string)built["state"]!);
        var prod = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/main-2026-12-07"), Clock);
        var into = Assert.Single(gh.Pulls, p => (string)p["base"]!["ref"]! == "main");
        Assert.Equal("release/main-2026-12-07", (string)into["head"]!["ref"]!);
        Assert.Contains("Same changes as tested on `release/uat-2026-12-07`", (string)into["body"]!);
        var record = JsonNode.Parse(OnRecords((string)prod["record"]!)!)!.AsObject();
        Assert.Equal((string)uat["record"]!, (string?)record["promotes"]!["record"]);
    }

    [Fact]
    public void Bar_3_e_status_reads_the_merge_and_the_checks_on_the_merge_commit_passing_failing_running_and_none()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        Build("PROJ-1");
        var opened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        var number = (int)opened["mr"]!["number"]!;

        // Not merged yet: the record says so and nothing else changes.
        var s0 = ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), Clock);
        Assert.Equal("open", (string)s0["releases"]![0]!["mr"]!["state"]!);

        // Merged by bob; the deploy's check is still running, Stangent's own release-status job is left out.
        gh.Merge(number, "bob", "mergesha0000000000000000000000000000000a");
        gh.Checks["mergesha0000000000000000000000000000000a"] = [Run("deploy-uat", "in_progress", null), Run("stangent-main / release-status", "in_progress", null)];
        var s1 = ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), Clock);
        Assert.Equal("running", (string)s1["releases"]![0]!["deploy"]!["result"]!);
        var path = (string)opened["record"]!;
        var record = JsonNode.Parse(OnRecords(path)!)!.AsObject();
        Assert.Equal("bob", (string?)record["mergedBy"]);
        Assert.Equal("mergesha0000000000000000000000000000000a", (string?)record["mr"]!["mergeCommit"]);
        Assert.Equal("running", (string)record["deploy"]!["result"]!);

        // --wait reads again while running: the deploy passes on the second read.
        var reads = 0;
        var s2 = ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true, Wait: TimeSpan.FromMinutes(5)), Clock, _ =>
        {
            if (++reads == 1) gh.Checks["mergesha0000000000000000000000000000000a"] = [Run("deploy-uat", "completed", "success"), Run("lint", "completed", "skipped")];
        });
        Assert.Equal(1, reads);
        Assert.Equal("passed", (string)s2["releases"]![0]!["deploy"]!["result"]!);
        record = JsonNode.Parse(OnRecords(path)!)!.AsObject();
        Assert.Equal("passed", (string)record["deploy"]!["result"]!);
        Assert.Equal("https://example.invalid/deploy-uat", (string?)record["deploy"]!["url"]);
        Assert.Contains("passed", OnRecords(Path.ChangeExtension(path, ".md"))!);
        Assert.Single(gh.Pulls, p => (string)p["head"]!["ref"]! == ReleaseRecords.Branch);
        // A passed deploy is final: a later run leaves it alone and says Jira can be told.
        var s3 = ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), Clock);
        Assert.Empty(s3["releases"]!.AsArray());
        Assert.Contains("release tickets", (string)s0["summary"]! + (string)s2["summary"]!);

        // A second release whose deploy fails; deployChecks names the deploy's check, so others don't count.
        Assert.Equal("failed", GitHubHost.Combine([Run("deploy-uat", "completed", "failure"), Run("tests", "completed", "success")], [], null).Result);
        Assert.Equal("passed", GitHubHost.Combine([Run("deploy-uat", "completed", "success"), Run("tests", "completed", "failure")], ["deploy-uat"], null).Result);
        Assert.Equal("unknown", GitHubHost.Combine([], [], null).Result);
        Assert.Equal("unknown", GitHubHost.Combine([Run("stangent-main / release-status", "in_progress", null)], [], null).Result);
    }

    [Fact]
    public void Bar_3_g_jira_only_after_a_passed_deploy_and_the_persons_yes_an_unreachable_status_listed()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        ReleaseBuild.Start(Repo(), new ReleaseBuild.Options("uat", ReleasePlan.Run(Repo(), null, new ReleasePlan.Options(["PROJ-1", "PROJ-2", "PROJ-3"], "dev", "uat")), Date: Day,
            Hold: new Dictionary<string, string> { ["PROJ-3"] = "waits for the business" }), Hooks());
        var opened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        var number = (int)opened["mr"]!["number"]!;
        var jira = new FakeJira();
        jira.Issue("PROJ-1", "In Progress", ("31", "Move to UAT", "In UAT"));
        jira.Issue("PROJ-2", "Blocked", ("11", "Unblock", "In Progress"));
        jira.Issue("PROJ-3", "In Progress", ("31", "Move to UAT", "In UAT"));
        var tracker = new JiraTracker(new StangentConfig.TicketsConfig { Site = "acme.atlassian.net", Projects = ["PROJ"] }, _ => Task.FromResult<IJiraTools>(jira), null);

        // Not merged / deploy unknown: refused, nothing read or posted.
        var early = Assert.Throws<StangentException>(() => ReleaseJira.Show(Repo(), host, tracker, "release/2026-12-07", null));
        Assert.Equal("deploy_not_passed", early.Code);
        Assert.Empty(jira.Writes);

        // A failed deploy: still nothing to post.
        gh.Merge(number, "bob", "mergesha0000000000000000000000000000000b");
        gh.Checks["mergesha0000000000000000000000000000000b"] = [Run("deploy-uat", "completed", "failure")];
        ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), Clock);
        Assert.Equal("deploy_not_passed", Assert.Throws<StangentException>(() => ReleaseJira.Show(Repo(), host, tracker, "release/2026-12-07", null)).Code);
        Assert.Empty(jira.Writes);

        // Re-run, passed: the list shown, nothing posted yet.
        gh.Checks["mergesha0000000000000000000000000000000b"] = [Run("deploy-uat", "completed", "success")];
        // A failed result is final for a plain status run; a re-run of the pipeline is read again by naming the branch.
        ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Branch: "release/2026-12-07", Push: true), Clock);
        var shown = ReleaseJira.Show(Repo(), host, tracker, "release/2026-12-07", null);
        Assert.Empty(jira.Writes);
        var items = shown["items"]!.AsArray().OfType<JsonObject>().ToDictionary(i => (string)i["key"]!);
        Assert.Equal("In Progress", (string?)items["PROJ-1"]["status"]!["from"]);
        Assert.Equal("In UAT", (string?)items["PROJ-1"]["status"]!["to"]);
        Assert.True((bool)items["PROJ-1"]["status"]!["reachable"]!);
        Assert.Contains($"!{number}", (string)items["PROJ-1"]["comment"]!);
        Assert.False((bool)items["PROJ-2"]["status"]!["reachable"]!);   // Blocked can't reach In UAT: listed, not forced
        Assert.Null(items["PROJ-3"]["status"]);                           // held back: a comment naming why, no move
        Assert.Contains("waits for the business", (string)items["PROJ-3"]["comment"]!);
        Assert.Contains("unreachable", ((string)shown["summary"]!).ToLowerInvariant());

        // The person's yes posts exactly that list: three comments, one move (PROJ-1 by transition 31), under their login.
        var posted = ReleaseJira.Post(Repo(), host, tracker, "release/2026-12-07", "Alice", Clock);
        Assert.Equal(3, jira.Writes.Count(w => w.Tool == "addOrEditJiraIssueComment"));
        var move = Assert.Single(jira.Writes, w => w.Tool is "executeWrite" or "transitionJiraIssue");
        Assert.Contains("31", System.Text.Json.JsonSerializer.Serialize(move.Args));
        Assert.Contains("PROJ-1", System.Text.Json.JsonSerializer.Serialize(move.Args));
        Assert.Equal(3, posted["posted"]!.AsArray().Count);
        var after = JsonNode.Parse(OnRecords((string)opened["record"]!)!)!.AsObject();
        Assert.Equal("Alice", (string?)after["jira"]!["by"]);
        Assert.Equal(3, after["jira"]!["posted"]!.AsArray().Count);

        // Never twice.
        Assert.Equal("already_posted", Assert.Throws<StangentException>(() => ReleaseJira.Post(Repo(), host, tracker, "release/2026-12-07", "Alice", Clock)).Code);
        Assert.Equal(4, jira.Writes.Count);
    }

    [Fact]
    public void Jira_post_is_refused_when_the_list_changed_since_it_was_shown()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        Build("PROJ-1");
        var opened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        gh.Merge((int)opened["mr"]!["number"]!, "bob", "mergesha0000000000000000000000000000000c");
        gh.Checks["mergesha0000000000000000000000000000000c"] = [Run("deploy-uat", "completed", "success")];
        ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), Clock);
        var jira = new FakeJira();
        jira.Issue("PROJ-1", "In Progress", ("31", "Move to UAT", "In UAT"));
        var tracker = new JiraTracker(new StangentConfig.TicketsConfig { Site = "acme.atlassian.net", Projects = ["PROJ"] }, _ => Task.FromResult<IJiraTools>(jira), null);
        Assert.Equal("not_shown", Assert.Throws<StangentException>(() => ReleaseJira.Post(Repo(), host, tracker, "release/2026-12-07", "Alice", Clock)).Code);
        ReleaseJira.Show(Repo(), host, tracker, "release/2026-12-07", null);
        jira.Issue("PROJ-1", "In UAT");   // someone moved it by hand since: the list shown is no longer what would be posted
        Assert.Equal("list_changed", Assert.Throws<StangentException>(() => ReleaseJira.Post(Repo(), host, tracker, "release/2026-12-07", "Alice", Clock)).Code);
        Assert.Empty(jira.Writes);
    }

    [Fact]
    public void A_tracker_that_lists_every_status_gets_a_note_that_the_move_may_still_be_refused()
    {
        // D642 (6): YouTrack offers every State value; its workflow decides only at the move.
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        Build("PROJ-1");
        var opened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        gh.Merge((int)opened["mr"]!["number"]!, "bob", "mergesha0000000000000000000000000000000d");
        gh.Checks["mergesha0000000000000000000000000000000d"] = [Run("deploy-uat", "completed", "success")];
        ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), Clock);
        var jira = new FakeJira();
        jira.Issue("PROJ-1", "In Progress", ("31", "Move to UAT", "In UAT"));
        IIssueTracker exact = new JiraTracker(new StangentConfig.TicketsConfig { Site = "acme.atlassian.net", Projects = ["PROJ"] }, _ => Task.FromResult<IJiraTools>(jira), null);

        var item = ReleaseJira.Show(Repo(), host, exact, "release/2026-12-07", null)["items"]![0]!;
        Assert.True((bool)item["status"]!["reachable"]!);
        Assert.Null(item["status"]!["note"]);

        var listed = ReleaseJira.Show(Repo(), host, new EveryStatus(exact), "release/2026-12-07", null)["items"]![0]!;
        Assert.True((bool)listed["status"]!["reachable"]!);
        Assert.Contains("may still refuse", (string?)listed["status"]!["note"]);
    }

    [Fact]
    public void YT_1_the_list_and_the_post_name_the_tracker_in_use_and_the_command_release_tickets()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        Build("PROJ-1");
        var opened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        gh.Merge((int)opened["mr"]!["number"]!, "bob", "mergesha0000000000000000000000000000000f");
        gh.Checks["mergesha0000000000000000000000000000000f"] = [Run("deploy-uat", "completed", "success")];
        var status = ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), Clock);
        Assert.Contains("stangent release tickets --branch release/2026-12-07", (string)status["summary"]!);
        var jira = new FakeJira();
        jira.Issue("PROJ-1", "In Progress", ("31", "Move to UAT", "In UAT"));
        IIssueTracker youtrack = new EveryStatus(new JiraTracker(new StangentConfig.TicketsConfig { Site = "acme.atlassian.net", Projects = ["PROJ"] }, _ => Task.FromResult<IJiraTools>(jira), null));

        var shown = ReleaseJira.Show(Repo(), host, youtrack, "release/2026-12-07", null);
        Assert.Equal("stangent release tickets --branch release/2026-12-07 --post", (string?)shown["next"]);
        Assert.Contains("under your YouTrack login", (string)shown["summary"]!);
        Assert.DoesNotContain("Jira", (string)shown["summary"]!);
        var posted = ReleaseJira.Post(Repo(), host, youtrack, "release/2026-12-07", "Alice", Clock);
        Assert.Contains("under Alice's YouTrack login", (string)posted["summary"]!);
        var again = Assert.Throws<StangentException>(() => ReleaseJira.Post(Repo(), host, youtrack, "release/2026-12-07", "Alice", Clock));
        Assert.StartsWith("YouTrack was told", again.Message);
    }

    [Fact]
    public void YT_3_a_release_already_told_shows_what_was_posted_reads_no_tracker_and_saves_nothing()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        Build("PROJ-1", "PROJ-2");
        var opened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        gh.Merge((int)opened["mr"]!["number"]!, "bob", "mergesha0000000000000000000000000000000e");
        gh.Checks["mergesha0000000000000000000000000000000e"] = [Run("deploy-uat", "completed", "success")];
        ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), Clock);
        var jira = new FakeJira();
        jira.Issue("PROJ-1", "In Progress", ("31", "Move to UAT", "In UAT"));
        jira.Issue("PROJ-2", "Blocked", ("11", "Unblock", "In Progress"));
        var tracker = new JiraTracker(new StangentConfig.TicketsConfig { Site = "acme.atlassian.net", Projects = ["PROJ"] }, _ => Task.FromResult<IJiraTools>(jira), null);
        ReleaseJira.Show(Repo(), host, tracker, "release/2026-12-07", null);
        ReleaseJira.Post(Repo(), host, tracker, "release/2026-12-07", "Alice", Clock);
        var saved = Path.Combine(root, ".stangent", "releases", "jira");

        // Shown again after the post: what was posted, from the record; the tracker never asked, nothing saved, no next step.
        var told = ReleaseJira.Show(Repo(), host, new NoTracker(), "release/2026-12-07", null);
        Assert.Equal("Alice", (string?)told["told"]!["by"]);
        Assert.Empty(told["items"]!.AsArray());
        Assert.Null(told["next"]);
        var summary = (string)told["summary"]!;
        Assert.Contains("Already told by Alice", summary);
        Assert.Contains("PROJ-1: comment", summary);
        Assert.Contains("In Progress → In UAT", summary);
        Assert.Contains("PROJ-2: comment", summary);
        Assert.Contains("no move", summary);
        Assert.False(Directory.Exists(saved) && Directory.EnumerateFiles(saved).Any());
        Assert.Equal("already_posted", Assert.Throws<StangentException>(() => ReleaseJira.Post(Repo(), host, tracker, "release/2026-12-07", "Alice", Clock)).Code);
    }

    /// <summary>A tracker that fails on any use: proves a step reads nothing from it.</summary>
    sealed class NoTracker : IIssueTracker
    {
        static Exception Used() => new InvalidOperationException("the tracker was used");
        public string Source => "none";
        public bool Replaying => false;
        public Task<Ticket> GetAsync(string key, CancellationToken ct = default) => throw Used();
        public Task<SavedFile> DownloadAsync(Ticket ticket, TicketAttachment attachment, string destination, CancellationToken ct = default) => throw Used();
        public Task<PostedComment> PostCommentAsync(string key, string markdown, CancellationToken ct = default) => throw Used();
        public Task<IReadOnlyList<TicketTransition>> TransitionsAsync(string key, CancellationToken ct = default) => throw Used();
        public Task TransitionAsync(string key, string transitionId, CancellationToken ct = default) => throw Used();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    sealed class EveryStatus(IIssueTracker inner) : IIssueTracker
    {
        public string Source => "youtrack";
        public bool Replaying => inner.Replaying;
        public bool ExactMoves => false;
        public Task<Ticket> GetAsync(string key, CancellationToken ct = default) => inner.GetAsync(key, ct);
        public Task<SavedFile> DownloadAsync(Ticket ticket, TicketAttachment attachment, string destination, CancellationToken ct = default) => inner.DownloadAsync(ticket, attachment, destination, ct);
        public Task<PostedComment> PostCommentAsync(string key, string markdown, CancellationToken ct = default) => inner.PostCommentAsync(key, markdown, ct);
        public Task<IReadOnlyList<TicketTransition>> TransitionsAsync(string key, CancellationToken ct = default) => inner.TransitionsAsync(key, ct);
        public Task TransitionAsync(string key, string transitionId, CancellationToken ct = default) => inner.TransitionAsync(key, transitionId, ct);
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    [Fact]
    public void Bar_3_h_a_hotfix_on_the_target_is_listed_and_its_back_merge_MR_opens_into_dev_on_yes()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        Build("PROJ-1");
        var opened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        var listed = Assert.Single(opened["targetOnly"]!.AsArray());
        Assert.Equal(sha["h30"], (string)listed!["commit"]!);
        Assert.Contains("release back-merge --from uat --into dev", (string)opened["backMerge"]!);

        var back = ReleaseBuild.BackMerge(Repo(), "uat", "dev", Day, Hooks());
        Assert.Equal("built", (string)back["state"]!);
        Assert.Equal("release/back-merge-uat-2026-12-07", (string)back["branch"]!);
        var msg = Git("log", "-1", "--format=%B", "release/back-merge-uat-2026-12-07");
        Assert.Contains($"(cherry picked from commit {sha["h30"]})", msg);
        Assert.Equal(sha["p7"], Git("rev-parse", "release/back-merge-uat-2026-12-07^"));   // cut from dev
        var mr = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/back-merge-uat-2026-12-07"), Clock);
        var into = Assert.Single(gh.Pulls, p => (string)p["head"]!["ref"]! == "release/back-merge-uat-2026-12-07");
        Assert.Equal("dev", (string)into["base"]!["ref"]!);
        Assert.Contains("Back-merge", (string)into["body"]!);
        var record = JsonNode.Parse(OnRecords((string)mr["record"]!)!)!.AsObject();
        Assert.Equal("backMerge", (string)record["kind"]!);
        Assert.StartsWith("specs/releases/dev/", (string)mr["record"]!);
    }

    [Fact]
    public void The_plan_reads_merged_MR_titles_so_a_commit_naming_no_ticket_is_found_by_its_MR()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        gh.Pulls.Add(new JsonObject
        {
            ["number"] = 41, ["title"] = "PROJ-7: tidy the seventh file", ["state"] = "closed", ["merged_at"] = "2026-12-06T10:00:00Z",
            ["merge_commit_sha"] = sha["p7"], ["head"] = new JsonObject { ["ref"] = "feature/tidy" }, ["base"] = new JsonObject { ["ref"] = "dev" },
            ["updated_at"] = "2026-12-06T10:00:00Z", ["body"] = "", ["html_url"] = "https://example.invalid/pull/41",
        });
        gh.Commits[41] = [sha["p7"]];
        var host = new GitHubHost(gh, "acme/shop");
        var mrs = host.Merged("dev", DateTimeOffset.Parse("2026-12-01T00:00:00Z"));
        var plan = ReleasePlan.Run(Repo(), null, new ReleasePlan.Options(["PROJ-7"], "dev", "uat", MergeRequests: mrs));
        var picked = Assert.Single(plan["picked"]!.AsArray());
        Assert.Equal(sha["p7"], (string)picked!["commit"]!);
        Assert.Equal("1 read", (string)plan["mergeRequests"]!);
    }

    [Fact]
    public void Pushes_only_release_branches_and_the_records_branch()
    {
        Script("shared");
        Assert.Equal("push_refused", Assert.Throws<StangentException>(() => CodeHosts.Push(root, sha["p1"], "uat", null)).Code);
        Assert.Equal("push_refused", Assert.Throws<StangentException>(() => CodeHosts.Push(root, sha["p1"], "dev", null)).Code);
        CodeHosts.Push(root, sha["p1"], "release/x", null);
        Assert.Equal(sha["p1"], Remote("release/x"));
    }

    [Fact]
    public void Fresh_check_records_survive_a_closed_records_MR_and_a_records_MR_that_failed_to_open()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        var src = ReleaseRecords.Fetch(root, host);
        ReleaseRecords.Publish(root, host, src, new Dictionary<string, string?> { ["specs/releases/uat/r1.json"] = "{}\n" }, "r1");
        gh.Close(gh.Pulls.Single(p => (string)p["head"]!["ref"]! == ReleaseRecords.Branch));
        ReleaseRecords.Publish(root, host, ReleaseRecords.Fetch(root, host), new Dictionary<string, string?> { ["specs/releases/uat/r2.json"] = "{}\n" }, "r2");
        Assert.NotNull(OnRecords("specs/releases/uat/r1.json"));   // never reached dev: kept
        Assert.NotNull(OnRecords("specs/releases/uat/r2.json"));
        Assert.Single(gh.Pulls, p => (string)p["head"]!["ref"]! == ReleaseRecords.Branch && (string)p["state"]! == "open");

        // CI may not be allowed to open PRs: the push worked, the MR didn't; the next change keeps the first record.
        gh.FailOpen = true;
        gh.Close(gh.Pulls.Single(p => (string)p["head"]!["ref"]! == ReleaseRecords.Branch && (string)p["state"]! == "open"));
        Assert.ThrowsAny<StangentException>(() => ReleaseRecords.Publish(root, host, ReleaseRecords.Fetch(root, host), new Dictionary<string, string?> { ["specs/releases/uat/s1.json"] = "{}\n" }, "s1"));
        gh.FailOpen = false;
        ReleaseRecords.Publish(root, host, ReleaseRecords.Fetch(root, host), new Dictionary<string, string?> { ["specs/releases/uat/s2.json"] = "{}\n" }, "s2");
        foreach (var f in new[] { "r1", "r2", "s1", "s2" }) Assert.NotNull(OnRecords($"specs/releases/uat/{f}.json"));
    }

    [Fact]
    public void Fresh_check_a_jira_post_whose_record_write_fails_never_posts_twice()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        Build("PROJ-1");
        var opened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        gh.Merge((int)opened["mr"]!["number"]!, "bob", "mergesha0000000000000000000000000000000d");
        gh.Checks["mergesha0000000000000000000000000000000d"] = [Run("deploy-uat", "completed", "success")];
        ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), Clock);
        var jira = new FakeJira();
        jira.Issue("PROJ-1", "In Progress", ("31", "Move to UAT", "In UAT"));
        var tracker = new JiraTracker(new StangentConfig.TicketsConfig { Site = "acme.atlassian.net", Projects = ["PROJ"] }, _ => Task.FromResult<IJiraTools>(jira), null);
        ReleaseJira.Show(Repo(), host, tracker, "release/2026-12-07", null);
        gh.FailRecordsRead = true;   // the record can't be written after the posts
        Assert.ThrowsAny<StangentException>(() => ReleaseJira.Post(Repo(), host, tracker, "release/2026-12-07", "Alice", Clock));
        Assert.Equal(2, jira.Writes.Count);
        jira.Issue("PROJ-1", "In UAT");   // the move happened
        gh.FailRecordsRead = false;
        var again = ReleaseJira.Post(Repo(), host, tracker, "release/2026-12-07", "Alice", Clock);
        Assert.Equal(2, jira.Writes.Count);   // nothing posted a second time; the record now says what was posted
        var record = JsonNode.Parse(OnRecords((string)opened["record"]!)!)!.AsObject();
        Assert.Equal("c1", (string?)record["jira"]!["posted"]![0]!["commentId"]);
        Assert.NotNull(record["jira"]!["posted"]![0]!["moved"]);
        Assert.Single(again["posted"]!.AsArray());
    }

    [Fact]
    public void Fresh_check_open_never_pushes_a_branch_whose_MR_was_merged_or_whose_prod_MR_is_open_on_the_tested_head()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        Build("PROJ-1", "PROJ-2");
        var uat = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        // A promotion before uat's MR is merged is refused, and only release.prod is a promotion's target.
        Assert.Equal("not_merged", Assert.Throws<StangentException>(() => ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/2026-12-07", "main"), Clock)).Code);
        gh.Merge((int)uat["mr"]!["number"]!, "bob", "mergesha0000000000000000000000000000000e");
        Assert.Equal("usage", Assert.Throws<StangentException>(() => ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/2026-12-07", "dev"), Clock)).Code);
        ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/2026-12-07", "main"), Clock);
        var tested = Remote("release/2026-12-07");
        ReleaseBuild.Drop(Repo(), "PROJ-2", "release/2026-12-07", "late", Hooks());
        Assert.Equal("already_merged", Assert.Throws<StangentException>(() => ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/2026-12-07"), Clock)).Code);
        Assert.Equal(tested, Remote("release/2026-12-07"));   // nothing pushed: the open prod MR still carries what uat tested
    }

    [Fact]
    public void Fresh_check_deploy_checks_leave_out_stangents_own_jobs_read_every_page_and_wait_for_a_named_check_not_started()
    {
        // A cancelled job of Stangent's own (a newer merge dropped it) isn't the deploy.
        Assert.Equal("passed", GitHubHost.Combine([Run("deploy-uat", "completed", "success"), Run("stangent-main / stangent", "completed", "cancelled"),
            Run("stangent-main / suite", "completed", "failure")], [], null).Result);
        // A named deploy check that hasn't started yet: still running, never passed early.
        Assert.Equal("running", GitHubHost.Combine([Run("build", "completed", "success")], ["deploy-uat"], null).Result);

        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        gh.Checks["sha2"] = [.. Enumerable.Range(0, 100).Select(i => Run($"job{i}", "completed", "success")), Run("deploy-uat", "completed", "failure")];
        Assert.Equal("failed", host.Checks("sha2", "uat", []).Result);   // the failure on page 2 is read
    }

    [Fact]
    public void RL_4_a_record_says_when_its_status_was_last_read_even_when_nothing_else_changed()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        Build("PROJ-1");
        var opened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        var path = (string)opened["record"]!;
        string RecordsBody() => (string)gh.Pulls.Single(p => (string)p["head"]!["ref"]! == ReleaseRecords.Branch)["body"]!;

        // Opened, never read: the record and the records MR say so.
        Assert.Null((string?)JsonNode.Parse(OnRecords(path)!)!["dates"]!["statusRead"]);
        Assert.Contains("| Status read | not yet: `stangent release status` reads it |", OnRecords(Path.ChangeExtension(path, ".md"))!);
        Assert.Contains("status not read yet", RecordsBody());

        // Read on the 8th: not merged, the read time kept.
        ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), new FixedTime(new DateTimeOffset(2026, 12, 8, 14, 2, 0, TimeSpan.Zero)));
        Assert.Equal("2026-12-08T14:02:00Z", (string?)JsonNode.Parse(OnRecords(path)!)!["dates"]!["statusRead"]);
        Assert.Contains("| Status read | 2026-12-08 14:02 UTC |", OnRecords(Path.ChangeExtension(path, ".md"))!);
        Assert.Contains("not merged (status read 2026-12-08 14:02 UTC)", RecordsBody());

        // Read again on the 10th, still nothing new: the new read time is written all the same, so a stale record can be told
        // from a true one.
        var again = ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), new FixedTime(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero)));
        Assert.False((bool)again["releases"]![0]!["changed"]!);
        Assert.Equal("2026-12-10T08:00:00Z", (string?)JsonNode.Parse(OnRecords(path)!)!["dates"]!["statusRead"]);
        Assert.Contains("not merged (status read 2026-12-10 08:00 UTC)", RecordsBody());

        // A read the host refuses keeps the last good read time.
        gh.FailChecks = true;
        gh.Merge((int)opened["mr"]!["number"]!, "bob", "mergesha0000000000000000000000000000000f");
        var refused = ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), new FixedTime(new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero)));
        Assert.NotNull((string?)refused["releases"]![0]!["error"]);
        Assert.Equal("2026-12-10T08:00:00Z", (string?)JsonNode.Parse(OnRecords(path)!)!["dates"]!["statusRead"]);
    }

    [Fact]
    public void RL_4_fresh_check_a_read_time_alone_never_opens_a_records_MR_so_merging_it_doesnt_feed_itself()
    {
        Script("shared");
        var gh = new FakeGitHub(remote);
        var host = new GitHubHost(gh, "acme/shop");
        Build("PROJ-1");
        var opened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        var path = (string)opened["record"]!;
        // Merged into uat with no check on the merge commit: the deploy reads unknown, so the record is never final.
        gh.Merge((int)opened["mr"]!["number"]!, "bob", "mergesha0000000000000000000000000000000g");
        ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), new FixedTime(new DateTimeOffset(2026, 12, 8, 8, 0, 0, TimeSpan.Zero)));
        Assert.Equal("unknown", (string)JsonNode.Parse(OnRecords(path)!)!["deploy"]!["result"]!);

        // While the records MR is open, a read time alone is written onto it.
        ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), new FixedTime(new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero)));
        Assert.Equal("2026-12-09T08:00:00Z", (string?)JsonNode.Parse(OnRecords(path)!)!["dates"]!["statusRead"]);

        // A person merges the records MR into dev; that push runs main.yml's `release status --push`: nothing new was read,
        // so no records MR opens again (else every merge of it would make the next one).
        var records = gh.Pulls.Single(p => (string)p["head"]!["ref"]! == ReleaseRecords.Branch);
        GitIn(remote, "update-ref", "refs/heads/dev", Remote(ReleaseRecords.Branch));
        gh.Merge((int)records["number"]!, "carol", Remote(ReleaseRecords.Branch));
        var after = ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), new FixedTime(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero)));
        Assert.Null(after["records"]);
        Assert.Single(gh.Pulls, p => (string)p["head"]!["ref"]! == ReleaseRecords.Branch);
        Assert.DoesNotContain("record(s)", (string)after["summary"]!);

        // Without --push, a read with nothing new says nothing changed.
        var dry = ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(), new FixedTime(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero)));
        Assert.DoesNotContain("changed, not written", (string)dry["summary"]!);

        // Something new read (the deploy now passes) opens the records MR again, the read time with it.
        gh.Checks["mergesha0000000000000000000000000000000g"] = [Run("deploy-uat", "completed", "success")];
        var news = ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), new FixedTime(new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero)));
        Assert.NotNull(news["records"]);
        Assert.Equal("2026-12-11T08:00:00Z", (string?)JsonNode.Parse(OnRecords(path)!)!["dates"]!["statusRead"]);
    }

    [Fact]
    public void Fresh_check_the_back_merge_skips_a_squashed_release_MR()
    {
        Script("shared");
        Git("checkout", "-q", "uat");
        Write("App/One.txt", "one\n");
        Write("App/Two.txt", "two\n");   // two of dev's commits squashed into one: no patch id matches
        Commit("squash", "Release release/2026-12-01 into uat (#9)");
        Git("checkout", "-q", "dev");
        var back = ReleaseBuild.BackMerge(Repo(), "uat", "dev", Day, Hooks());
        Assert.Equal(1, (int)back["picked"]!);   // the hotfix only, not the release that came from dev
    }

    static JsonObject Run(string name, string status, string? conclusion) => new()
    {
        ["name"] = name, ["status"] = status, ["conclusion"] = conclusion, ["html_url"] = $"https://example.invalid/{name.Split(' ')[^1]}",
        ["completed_at"] = conclusion is null ? null : "2026-12-07T10:00:00Z",
    };

    sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>GitHub's pulls, commits and checks, kept in memory; a PR's head is read from the bare remote.</summary>
    sealed class FakeGitHub(string remote) : IGitHubApi
    {
        public List<JsonObject> Pulls { get; } = [];
        public Dictionary<int, List<string>> Commits { get; } = [];
        public Dictionary<string, JsonObject[]> Checks { get; } = new(StringComparer.Ordinal);
        public bool FailOpen { get; set; }
        public bool FailRecordsRead { get; set; }
        public bool FailChecks { get; set; }
        int next = 100;

        public void Close(JsonObject pr) => pr["state"] = "closed";

        public void Merge(int number, string by, string mergeSha)
        {
            var p = Pulls.Single(x => (int)x["number"]! == number);
            p["state"] = "closed";
            p["merged"] = true;
            p["merged_at"] = "2026-12-07T09:30:00Z";
            p["merged_by"] = new JsonObject { ["login"] = by };
            p["merge_commit_sha"] = mergeSha;
        }

        static Dictionary<string, string> Query(string path) =>
            (path.Contains('?') ? path[(path.IndexOf('?') + 1)..] : "").Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(kv => kv.Split('=', 2)).ToDictionary(kv => kv[0], kv => Uri.UnescapeDataString(kv.Length > 1 ? kv[1] : ""));

        public JsonNode Get(string path)
        {
            var bare = path.Split('?')[0];
            var q = Query(path);
            if (bare == "repos/acme/shop") return new JsonObject { ["default_branch"] = "dev", ["full_name"] = "acme/shop" };
            if (bare == "repos/acme/shop/pulls")
            {
                if (q.GetValueOrDefault("page", "1") != "1") return new JsonArray();
                if (FailRecordsRead && q.GetValueOrDefault("head") == "acme:" + ReleaseRecords.Branch) throw new StangentException("github_failed", "GitHub is down", ExitCodes.Failed);
                IEnumerable<JsonObject> list = Pulls;
                if (q.TryGetValue("state", out var state) && state != "all") list = list.Where(p => (string)p["state"]! == state);
                if (q.TryGetValue("head", out var head)) list = list.Where(p => "acme:" + (string)p["head"]!["ref"]! == head);
                if (q.TryGetValue("base", out var b)) list = list.Where(p => (string)p["base"]!["ref"]! == b);
                return new JsonArray([.. list.Select(p => (JsonNode)p.DeepClone())]);
            }
            var parts = bare.Split('/');
            if (parts.Length >= 5 && parts[3] == "pulls" && int.TryParse(parts[4], out var n))
            {
                if (parts.Length == 6 && parts[5] == "commits")
                    return q.GetValueOrDefault("page", "1") != "1" ? new JsonArray() : new JsonArray([.. (Commits.GetValueOrDefault(n) ?? []).Select(s => (JsonNode)new JsonObject { ["sha"] = s })]);
                return Pull(n).DeepClone();
            }
            if (parts.Length == 6 && parts[3] == "commits" && parts[5] == "check-runs")
            {
                if (FailChecks) throw new StangentException("github_failed", "403: checks can't be read", ExitCodes.Failed);
                var runs = Checks.GetValueOrDefault(parts[4]) ?? [];
                var size = int.Parse(q.GetValueOrDefault("per_page", "30"));
                var page = int.Parse(q.GetValueOrDefault("page", "1"));
                return new JsonObject { ["total_count"] = runs.Length, ["check_runs"] = new JsonArray([.. runs.Skip((page - 1) * size).Take(size).Select(r => (JsonNode)r.DeepClone())]) };
            }
            if (parts.Length == 6 && parts[3] == "commits" && parts[5] == "status")
                return new JsonObject { ["state"] = "pending", ["statuses"] = new JsonArray() };
            throw new StangentException("not_found", $"fake GitHub has no {path}", ExitCodes.NotFound);
        }

        JsonObject Pull(int n) => Pulls.SingleOrDefault(p => (int)p["number"]! == n) ?? throw new StangentException("not_found", $"no PR {n}", ExitCodes.NotFound);

        public JsonNode Send(string method, string path, JsonObject body)
        {
            var parts = path.Split('?')[0].Split('/');
            if (method == "POST" && path == "repos/acme/shop/pulls")
            {
                if (FailOpen) throw new StangentException("github_forbidden", "GitHub Actions is not permitted to create pull requests", ExitCodes.Failed);
                var head = (string)body["head"]!;
                if (Pulls.Any(p => (string)p["head"]!["ref"]! == head && (string)p["base"]!["ref"]! == (string)body["base"]! && (string)p["state"]! == "open"))
                    throw new StangentException("github_failed", "A pull request already exists", ExitCodes.Failed);
                var n = next++;
                var pr = new JsonObject
                {
                    ["number"] = n, ["html_url"] = $"https://example.invalid/pull/{n}", ["state"] = "open", ["merged"] = false,
                    ["title"] = (string)body["title"]!, ["body"] = (string)body["body"]!, ["created_at"] = "2026-12-07T09:00:00Z",
                    ["head"] = new JsonObject { ["ref"] = head, ["sha"] = GitIn(remote, "rev-parse", "refs/heads/" + head), ["repo"] = new JsonObject { ["full_name"] = "acme/shop" } },
                    ["base"] = new JsonObject { ["ref"] = (string)body["base"]!, ["repo"] = new JsonObject { ["full_name"] = "acme/shop" } },
                };
                Pulls.Add(pr);
                return pr.DeepClone();
            }
            if (method == "PATCH" && parts.Length == 5 && parts[3] == "pulls")
            {
                var pr = Pull(int.Parse(parts[4]));
                foreach (var (k, v) in body) pr[k] = v?.DeepClone();
                return pr.DeepClone();
            }
            throw new StangentException("not_found", $"fake GitHub has no {method} {path}", ExitCodes.NotFound);
        }
    }

    /// <summary>Atlassian's MCP for a few tickets: each one's status and the transitions its workflow offers from there.</summary>
    sealed class FakeJira : IJiraTools
    {
        readonly Dictionary<string, (string Status, (string Id, string Name, string To)[] Moves)> issues = new(StringComparer.Ordinal);
        public List<(string Tool, IReadOnlyDictionary<string, object?> Args)> Writes { get; } = [];
        int comments;

        public void Issue(string key, string status, params (string Id, string Name, string To)[] moves) => issues[key] = (status, moves);

        static ToolResult Result(string tool, JsonObject payload) =>
            new(tool, new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = payload.ToJsonString() }) }, payload.ToJsonString(), null);

        public Task<IReadOnlyList<string>> ToolNamesAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>(["getJiraIssue", "addOrEditJiraIssueComment", "executeRead", "executeWrite"]);

        public Task<ToolResult> CallAsync(string tool, IReadOnlyDictionary<string, object?> args, CancellationToken ct = default)
        {
            var key = (string?)args.GetValueOrDefault("issueIdOrKey")
                ?? (args.GetValueOrDefault("inputs") as IReadOnlyDictionary<string, object?>)?.GetValueOrDefault("issueIdOrKey") as string
                ?? (args.GetValueOrDefault("inputs") as Dictionary<string, object?>)?.GetValueOrDefault("issueIdOrKey") as string
                ?? throw new InvalidOperationException($"no key in {tool}");
            var (status, moves) = issues[key];
            switch (tool)
            {
                case "getJiraIssue":
                    return Task.FromResult(Result(tool, new JsonObject
                    {
                        ["data"] = new JsonObject
                        {
                            ["key"] = key, ["id"] = "10" + key[^1], ["fields"] = new JsonObject
                            {
                                ["summary"] = $"Ticket {key}", ["status"] = new JsonObject { ["name"] = status }, ["issuetype"] = new JsonObject { ["name"] = "Story" },
                                ["comment"] = new JsonObject { ["comments"] = new JsonArray(), ["total"] = 0 },
                            },
                        },
                    }));
                case "executeRead" when (string?)args.GetValueOrDefault("name") == "getTransitionsForJiraIssue":
                    return Task.FromResult(Result(tool, new JsonObject
                    {
                        ["data"] = new JsonObject
                        {
                            ["transitions"] = new JsonArray([.. moves.Select(m => (JsonNode)new JsonObject { ["id"] = m.Id, ["name"] = m.Name, ["to"] = new JsonObject { ["name"] = m.To } })]),
                        },
                    }));
                case "addOrEditJiraIssueComment":
                    Writes.Add((tool, args));
                    return Task.FromResult(Result(tool, new JsonObject { ["data"] = new JsonObject { ["commentId"] = $"c{++comments}" } }));
                case "executeWrite" when (string?)args.GetValueOrDefault("name") == "transitionJiraIssue":
                    Writes.Add((tool, args));
                    return Task.FromResult(Result(tool, new JsonObject { ["ok"] = true }));
                default:
                    throw new StangentException("jira_unknown_tool", $"fake Jira has no {tool} {args.GetValueOrDefault("name")}", ExitCodes.Failed);
            }
        }

        public Task<DownloadedAttachment> DownloadAttachmentAsync(string cloudId, string attachmentId, string destination, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
