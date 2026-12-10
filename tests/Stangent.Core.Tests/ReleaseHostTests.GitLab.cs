using System.Text.Json.Nodes;
using Stangent.Tickets.Release;

namespace Stangent.Core.Tests;

/// <summary>
/// Phase 7b layer 4 (D613, D643): the same code-host contract on GitLab merge requests and pipelines, against a GitLab that
/// answers from memory and the same bare remote. Bar 4 is bar 3's (a), (b), (c), (e) and (f) on GitLab; the steps above the
/// contract (<see cref="ReleaseHost"/>, <see cref="ReleaseRecords"/>) are the ones GitHub uses, unchanged.
/// </summary>
public sealed partial class ReleaseHostTests
{
    const string Project = "acme/team/shop";   // a subgroup: GitLab paths can be deeper than owner/name

    [Fact]
    public void Bar_4_a_b_f_on_GitLab_open_pushes_one_MR_a_rerun_edits_it_and_the_records_MR_is_updated_in_place()
    {
        Script("shared");
        var gl = new FakeGitLab(remote);
        var host = new GitLabHost(gl, Project);
        Assert.Equal("gitlab", host.Name);
        Assert.Equal("built", (string)Build("PROJ-1", "PROJ-2", "PROJ-3")["state"]!);

        // (a) one MR into uat, its description the release check and the hidden key; the source branch is kept on merge, since
        // a shared branch is promoted to prod later from the same branch.
        var opened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        var mr = Assert.Single(gl.Mrs, m => (string)m["target_branch"]! == "uat");
        Assert.Equal("release/2026-12-07", (string)mr["source_branch"]!);
        Assert.Contains("# Release `release/2026-12-07` into `uat`", (string)mr["description"]!);
        Assert.Contains("<!-- stangent-release: release/2026-12-07 -> uat -->", (string)mr["description"]!);
        Assert.False((bool)mr["remove_source_branch"]!);
        Assert.Equal("opened", (string)opened["mr"]!["state"]!);
        Assert.Equal(Remote("release/2026-12-07"), Git("rev-parse", "release/2026-12-07"));
        Assert.Equal(sha["base"], Remote("main"));

        // (f) the record takes the MR's project number (iid) and its link, and goes to the one records MR into the default branch.
        var path = $"specs/releases/uat/2026-12-07-{mr["iid"]}.json";
        Assert.Equal(path, (string)opened["record"]!);
        var record = JsonNode.Parse(OnRecords(path)!)!.AsObject();
        Assert.Equal((int)mr["iid"]!, (int)record["mr"]!["number"]!);
        Assert.Equal((string)mr["web_url"]!, (string)record["mr"]!["url"]!);
        var records = Assert.Single(gl.Mrs, m => (string)m["source_branch"]! == ReleaseRecords.Branch);
        Assert.Equal("dev", (string)records["target_branch"]!);
        Assert.Contains(path, (string)records["description"]!);
        var recordsHead = Remote(ReleaseRecords.Branch);

        // (b) a re-run after the branch changed edits the same MR, never a second.
        ReleaseBuild.Drop(Repo(), "PROJ-2", "release/2026-12-07", "not approved", Hooks());
        var again = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/2026-12-07"), Clock);
        Assert.Equal("edited", (string)again["mr"]!["state"]!);
        Assert.Equal(2, gl.Mrs.Count);
        Assert.Contains("left out", (string)gl.Mrs[0]["description"]!);
        Assert.Equal(recordsHead, GitIn(remote, "rev-parse", Remote(ReleaseRecords.Branch) + "^"));   // (f) a new commit on the same records MR

        // A closed MR is reopened, not opened again.
        gl.Mrs[0]["state"] = "closed";
        var reopened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/2026-12-07"), Clock);
        Assert.Equal("opened", (string)gl.Mrs[0]["state"]!);
        Assert.Equal(2, gl.Mrs.Count);
        Assert.Equal((int)mr["iid"]!, (int)reopened["mr"]!["number"]!);
    }

    [Fact]
    public void Bar_4_c_on_GitLab_a_shared_promotion_opens_an_MR_into_prod_from_the_same_tested_branch()
    {
        Script("shared");
        var gl = new FakeGitLab(remote);
        var host = new GitLabHost(gl, Project);
        Build("PROJ-1");
        var uat = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        gl.Merge((int)uat["mr"]!["number"]!, "bob", merge: "mergesha00000000000000000000000000000001");
        var prod = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/2026-12-07", "main"), Clock);
        var into = Assert.Single(gl.Mrs, m => (string)m["target_branch"]! == "main");
        Assert.Equal("release/2026-12-07", (string)into["source_branch"]!);
        Assert.Contains("Same branch as tested on `uat`", (string)into["description"]!);
        // Bar 6 (D650): prod's own head (merge into main), then the tested check's details, never uat's next steps.
        Assert.Contains("1. **Read and merge this MR into `main`.**", (string)into["description"]!);
        Assert.DoesNotContain("Read and merge this MR into `uat`", (string)into["description"]!);
        Assert.Contains(ReleaseRecord.BodyMarker, (string)into["description"]!);
        var record = JsonNode.Parse(OnRecords((string)prod["record"]!)!)!.AsObject();
        Assert.Equal("promotion", (string)record["kind"]!);
        Assert.Equal((string)uat["record"]!, (string?)record["promotes"]!["record"]);
    }

    [Fact]
    public void A_shared_branch_deleted_when_uats_MR_merged_is_pushed_back_at_the_tested_head_for_the_promotion()
    {
        // GitLab's merge page offers "Delete source branch"; GitHub can delete merged branches by itself. The branch is gone,
        // but nothing else pushed to it: putting back exactly what uat tested overwrites nobody's work.
        Script("shared");
        var gl = new FakeGitLab(remote);
        var host = new GitLabHost(gl, Project);
        Build("PROJ-1");
        var uat = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        var tested = Remote("release/2026-12-07");
        gl.Merge((int)uat["mr"]!["number"]!, "bob", merge: "mergesha00000000000000000000000000000002");
        GitIn(remote, "update-ref", "-d", "refs/heads/release/2026-12-07");
        var prod = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/2026-12-07", "main"), Clock);
        Assert.Equal(tested, Remote("release/2026-12-07"));
        Assert.Single(gl.Mrs, m => (string)m["target_branch"]! == "main");
        Assert.Equal("promotion", (string)JsonNode.Parse(OnRecords((string)prod["record"]!)!)!["kind"]!);
    }

    [Fact]
    public void Bar_4_e_on_GitLab_status_reads_the_merge_and_the_pipeline_jobs_on_the_merge_commit()
    {
        Script("shared");
        var gl = new FakeGitLab(remote);
        var host = new GitLabHost(gl, Project);
        Build("PROJ-1");
        var opened = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        var number = (int)opened["mr"]!["number"]!;
        var path = (string)opened["record"]!;

        // Merged by bob with a merge commit; the deploy job still running, Stangent's own job left out.
        gl.Merge(number, "bob", merge: "mergesha0000000000000000000000000000000a");
        gl.Statuses["mergesha0000000000000000000000000000000a"] = [Job("deploy", "running"), Job("release-status", "running")];
        var s1 = ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true), Clock);
        Assert.Equal("running", (string)s1["releases"]![0]!["deploy"]!["result"]!);
        var record = JsonNode.Parse(OnRecords(path)!)!.AsObject();
        Assert.Equal("bob", (string?)record["mergedBy"]);
        Assert.Equal("2026-12-07T09:30:00Z", (string?)record["dates"]!["merged"]);
        Assert.Equal("mergesha0000000000000000000000000000000a", (string?)record["mr"]!["mergeCommit"]);

        // --wait reads again: the deploy job passes.
        var s2 = ReleaseHost.Status(Repo(), host, new ReleaseHost.StatusOptions(Push: true, Wait: TimeSpan.FromMinutes(5)), Clock,
            _ => gl.Statuses["mergesha0000000000000000000000000000000a"] = [Job("deploy", "success"), Job("lint", "skipped")]);
        Assert.Equal("passed", (string)s2["releases"]![0]!["deploy"]!["result"]!);
        record = JsonNode.Parse(OnRecords(path)!)!.AsObject();
        Assert.Equal("passed", (string)record["deploy"]!["result"]!);
        Assert.Equal("https://example.invalid/jobs/deploy", (string?)record["deploy"]!["url"]);
        Assert.Single(gl.Mrs, m => (string)m["source_branch"]! == ReleaseRecords.Branch);

        // A failing deploy job on another merge reads failed.
        Assert.Equal("failed", host.Checks("mergesha0000000000000000000000000000000b", "uat", []).Result);
    }

    [Fact]
    public void On_GitLab_the_merge_commit_is_the_merge_commit_else_the_squash_else_the_head_of_a_fast_forward()
    {
        Script("shared");
        var gl = new FakeGitLab(remote);
        var host = new GitLabHost(gl, Project);
        CodeHosts.Push(root, sha["p1"], "release/x", null);
        var mr = host.Open("release/x", "uat", "t", "b");
        Assert.Null(host.Read(mr.Number).MergeCommit);   // open: none yet
        gl.Merge(mr.Number, "bob", merge: null, squash: "squashsha");
        Assert.Equal("squashsha", host.Read(mr.Number).MergeCommit);
        gl.Merge(mr.Number, "bob", merge: null, squash: null);
        Assert.Equal((string)gl.Mrs[0]["sha"]!, host.Read(mr.Number).MergeCommit);   // fast-forward: the MR's head is the target's
        gl.Merge(mr.Number, "bob", merge: "mergesha", squash: "squashsha");
        Assert.Equal("mergesha", host.Read(mr.Number).MergeCommit);
        Assert.Equal("merged", host.Read(mr.Number).State);
    }

    [Fact]
    public void GitLab_job_statuses_read_as_passed_failed_or_running_like_GitHubs_checks()
    {
        // GitLab's own words for a job: success and skipped pass; failed and canceled fail; the rest are still to come.
        Assert.Equal("passed", GitLabHost.Combine([Job("deploy", "success"), Job("lint", "skipped")], []).Result);
        Assert.Equal("failed", GitLabHost.Combine([Job("deploy", "success"), Job("tests", "failed")], []).Result);
        Assert.Equal("failed", GitLabHost.Combine([Job("deploy", "canceled")], []).Result);
        foreach (var waiting in new[] { "created", "pending", "running", "preparing", "waiting_for_resource", "scheduled" })
            Assert.Equal("running", GitLabHost.Combine([Job("deploy", waiting)], []).Result);
        // deployChecks names the deploy: other jobs don't count, and a named job not there yet is waited for.
        Assert.Equal("passed", GitLabHost.Combine([Job("deploy", "success"), Job("tests", "failed")], ["deploy"]).Result);
        Assert.Equal("running", GitLabHost.Combine([Job("tests", "success")], ["deploy"]).Result);
        // A job allowed to fail doesn't fail the pipeline, as GitLab reads it, unless the team named it as the deploy.
        Assert.Equal("passed", GitLabHost.Combine([Job("deploy", "success"), Job("audit", "failed", allowFailure: true)], []).Result);
        Assert.Equal("failed", GitLabHost.Combine([Job("deploy", "failed", allowFailure: true)], ["deploy"]).Result);
        // A manual job nobody started isn't the deploy, unless named: then it is waiting for a person.
        Assert.Equal("passed", GitLabHost.Combine([Job("deploy", "success"), Job("teardown", "manual")], []).Result);
        Assert.Equal("unknown", GitLabHost.Combine([Job("teardown", "manual")], []).Result);
        Assert.Equal("running", GitLabHost.Combine([Job("deploy-prod", "manual")], ["deploy-prod"]).Result);
        // Stangent's own jobs are never the deploy; none at all is unknown.
        Assert.Equal("unknown", GitLabHost.Combine([Job("release-status", "running")], []).Result);
        Assert.Equal("unknown", GitLabHost.Combine([], []).Result);

        // Every page is read: a failure on the second page of statuses isn't missed.
        Script("shared");
        var gl = new FakeGitLab(remote);
        gl.Statuses["many"] = [.. Enumerable.Range(0, 100).Select(i => Job($"job-{i}", "success")), Job("deploy", "failed")];
        Assert.Equal("failed", new GitLabHost(gl, Project).Checks("many", "uat", []).Result);
    }

    [Fact]
    public void On_GitLab_the_plan_reads_merged_MR_titles_so_a_commit_naming_no_ticket_is_found_by_its_MR()
    {
        Script("shared");
        var gl = new FakeGitLab(remote);
        gl.Mrs.Add(new JsonObject
        {
            ["iid"] = 41, ["title"] = "PROJ-7: tidy the seventh file", ["state"] = "merged", ["merged_at"] = "2026-12-06T10:00:00Z",
            ["updated_at"] = "2026-12-06T10:00:00Z", ["source_branch"] = "feature/tidy", ["target_branch"] = "dev", ["description"] = "",
            ["web_url"] = "https://example.invalid/-/merge_requests/41", ["sha"] = sha["p7"], ["merge_commit_sha"] = null, ["squash_commit_sha"] = null,
        });
        gl.Commits[41] = [sha["p7"]];
        var mrs = new GitLabHost(gl, Project).Merged("dev", DateTimeOffset.Parse("2026-12-01T00:00:00Z"));
        Assert.Equal("!41", Assert.Single(mrs).Id);
        var plan = ReleasePlan.Run(Repo(), null, new ReleasePlan.Options(["PROJ-7"], "dev", "uat", MergeRequests: mrs));
        Assert.Equal(sha["p7"], (string)Assert.Single(plan["picked"]!.AsArray())!["commit"]!);
    }

    [Theory]
    [InlineData(null, "git@gitlab.com:acme/team/shop.git", "gitlab", "gitlab.com", "acme/team/shop")]
    [InlineData(null, "https://gitlab.com/acme/shop.git", "gitlab", "gitlab.com", "acme/shop")]
    [InlineData(null, "https://oauth2:secret@gitlab.acme.io/team/shop", "gitlab", "gitlab.acme.io", "team/shop")]
    [InlineData(null, "ssh://git@gitlab.acme.io:2222/team/shop.git", "gitlab", "gitlab.acme.io", "team/shop")]
    [InlineData("gitlab", "https://git.acme.io/team/shop.git", "gitlab", "git.acme.io", "team/shop")]
    [InlineData(null, "git@github.com:acme/shop.git", "github", "github.com", "acme/shop")]
    [InlineData(null, "https://github.com/acme/shop", "github", "github.com", "acme/shop")]
    [InlineData("github", "https://gitlab.com/acme/shop.git", "github", null, null)]
    public void The_code_host_is_picked_from_origin_or_from_adapters_codeHost(string? setting, string origin, string kind, string? host, string? project)
    {
        var picked = CodeHosts.Pick(setting, origin, githubRepository: setting == "github" ? "acme/shop" : null);
        Assert.Equal(kind, picked.Kind);
        if (host is not null) Assert.Equal(host, picked.Host);
        if (project is not null) Assert.Equal(project, picked.Repo);
        Assert.DoesNotContain("secret", picked.Host + picked.Repo);   // a token in the remote's address never leaves it
    }

    [Fact]
    public void A_remote_on_neither_host_is_refused_and_says_how_to_name_GitLab()
    {
        var e = Assert.Throws<StangentException>(() => CodeHosts.Pick(null, "https://git.acme.io/team/shop.git", null));
        Assert.Equal("unknown_code_host", e.Code);
        Assert.Contains("codeHost: gitlab", e.Message);
        Assert.Equal("unknown_code_host", Assert.Throws<StangentException>(() => CodeHosts.Pick("bitbucket", "https://github.com/a/b", null)).Code);
        Assert.Equal("unknown_code_host", Assert.Throws<StangentException>(() => CodeHosts.Pick(null, "", null)).Code);
        // In a GitHub job, GITHUB_REPOSITORY says it's GitHub whatever origin looks like.
        Assert.Equal("github", CodeHosts.Pick(null, "", "acme/shop").Kind);
    }

    [Fact]
    public void Fresh_check_GitLab_reads_only_the_target_branchs_jobs_so_a_fast_forward_merge_isnt_read_by_the_release_branchs_tests()
    {
        // Fast-forward: the merge commit is the release branch's head, which already carries that branch's passed test jobs.
        Script("shared");
        var gl = new FakeGitLab(remote);
        var host = new GitLabHost(gl, Project);
        gl.Statuses["ffsha"] = [Job("tests", "success", @ref: "release/2026-12-07")];
        Assert.Equal("unknown", host.Checks("ffsha", "uat", []).Result);
        Assert.Equal("running", host.Checks("ffsha", "uat", ["deploy"]).Result);
        gl.Statuses["ffsha"] = [Job("tests", "success", @ref: "release/2026-12-07"), Job("deploy", "failed", @ref: "uat")];
        Assert.Equal("failed", host.Checks("ffsha", "uat", []).Result);
    }

    [Fact]
    public void Fresh_check_a_named_deploy_that_was_skipped_is_never_read_as_passed()
    {
        // A failed build makes GitLab skip the deploy job after it; nothing was deployed, so Jira must not be told.
        Assert.Equal("failed", GitLabHost.Combine([Job("build", "failed"), Job("deploy", "skipped")], ["deploy"]).Result);
        Assert.Equal("passed", GitLabHost.Combine([Job("deploy", "success"), Job("lint", "skipped")], []).Result);
        // The same on GitHub: a named check that was skipped didn't run.
        Assert.Equal("failed", GitHubHost.Combine([Run("deploy-uat", "completed", "skipped")], ["deploy-uat"], null).Result);
        Assert.Equal("passed", GitHubHost.Combine([Run("deploy-uat", "completed", "success"), Run("lint", "completed", "skipped")], [], null).Result);
    }

    [Fact]
    public void Fresh_check_a_closed_MR_GitLab_wont_reopen_gives_a_new_MR_not_a_closed_one_reported_reopened()
    {
        Script("shared");
        var gl = new FakeGitLab(remote);
        var host = new GitLabHost(gl, Project);
        Build("PROJ-1");
        ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions(), Clock);
        gl.Mrs[0]["state"] = "closed";
        GitIn(remote, "update-ref", "-d", "refs/heads/release/2026-12-07");   // its branch gone: GitLab leaves it closed
        var again = ReleaseHost.Open(Repo(), host, new ReleaseHost.OpenOptions("release/2026-12-07"), Clock);
        Assert.Equal("opened anew", (string)again["mr"]!["state"]!);
        var open = Assert.Single(gl.Mrs, m => (string)m["target_branch"]! == "uat" && (string)m["state"]! == "opened");
        Assert.Equal((int)open["iid"]!, (int)again["mr"]!["number"]!);
    }

    [Fact]
    public void Fresh_check_glab_errors_keep_their_HTTP_code_so_a_busy_GitLab_is_tried_again()
    {
        // glab prints GitLab's own message when the answer is JSON: `glab: 500 Internal Server Error`, no "(HTTP 500)".
        string[] args = ["api", "--hostname", "gitlab.com", "-X", "POST", "projects/a%2Fb/merge_requests"];
        var busy = GlabApi.Failure("gitlab.com", args, "{\"message\":\"500 Internal Server Error\"}", "glab: 500 Internal Server Error\n");
        Assert.Equal("gitlab_failed", busy.Code);
        Assert.Contains("HTTP 500", busy.Message);
        Assert.True(Stangent.Tickets.Ci.Transient.IsBusy(busy.Message));
        Assert.Equal("not_found", GlabApi.Failure("gitlab.com", args, "{\"message\":\"404 Project Not Found\"}", "glab: 404 Project Not Found\n").Code);
        Assert.Equal("glab_auth", GlabApi.Failure("gitlab.com", args, "{\"message\":\"401 Unauthorized\"}", "glab: 401 Unauthorized\n").Code);
        Assert.Equal("gitlab_forbidden", GlabApi.Failure("gitlab.com", args, "{\"message\":\"403 Forbidden\"}", "glab: 403 Forbidden\n").Code);
        Assert.Contains("HTTP 502", GlabApi.Failure("gitlab.com", args, "<html>bad gateway</html>", "glab: HTTP 502\n").Message);
    }

    [Fact]
    public void Fresh_check_a_default_port_is_dropped_and_an_address_with_no_server_says_so_even_with_codeHost_set()
    {
        Assert.Equal("gitlab.com", CodeHosts.Pick(null, "https://gitlab.com:443/acme/shop.git", null).Host);
        Assert.Equal("gitlab.acme.io:8443", CodeHosts.Pick(null, "https://gitlab.acme.io:8443/acme/shop.git", null).Host);
        var e = Assert.Throws<StangentException>(() => CodeHosts.Pick("gitlab", "git@gitlab-work:team/shop.git", null));
        Assert.Equal("unknown_code_host", e.Code);
        Assert.DoesNotContain("write `adapters", e.Message);
        Assert.Contains("server", e.Message);
    }

    static JsonObject Job(string name, string status, bool allowFailure = false, string @ref = "uat") => new()
    {
        ["name"] = name, ["status"] = status, ["allow_failure"] = allowFailure, ["ref"] = @ref, ["target_url"] = $"https://example.invalid/jobs/{name}",
        ["finished_at"] = status is "success" or "failed" or "canceled" or "skipped" ? "2026-12-07T10:00:00Z" : null,
    };

    /// <summary>GitLab's merge requests, commits and commit statuses for one project, kept in memory; an MR's head is read
    /// from the bare remote. Paths are the API's own, relative to <c>/api/v4</c>, the project by its URL-encoded path.</summary>
    sealed class FakeGitLab(string remote) : IGitLabApi
    {
        public List<JsonObject> Mrs { get; } = [];
        public Dictionary<int, List<string>> Commits { get; } = [];
        public Dictionary<string, JsonObject[]> Statuses { get; } = new(StringComparer.Ordinal)
        {
            ["mergesha0000000000000000000000000000000b"] = [Job("deploy", "failed")],
        };
        int next = 1;
        static readonly string Id = Uri.EscapeDataString(Project);

        public void Merge(int iid, string by, string? merge, string? squash = null)
        {
            var m = Mr(iid);
            m["state"] = "merged";
            m["merged_at"] = "2026-12-07T09:30:00Z";
            m["merge_user"] = new JsonObject { ["username"] = by };
            m["merge_commit_sha"] = merge;
            m["squash_commit_sha"] = squash;
        }

        static Dictionary<string, string> Query(string path) =>
            (path.Contains('?') ? path[(path.IndexOf('?') + 1)..] : "").Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(kv => kv.Split('=', 2)).ToDictionary(kv => kv[0], kv => Uri.UnescapeDataString(kv.Length > 1 ? kv[1] : ""));

        static JsonArray Page<T>(IEnumerable<T> items, Dictionary<string, string> q, Func<T, JsonNode> one)
        {
            var size = int.Parse(q.GetValueOrDefault("per_page", "20"));
            var page = int.Parse(q.GetValueOrDefault("page", "1"));
            return new JsonArray([.. items.Skip((page - 1) * size).Take(size).Select(one)]);
        }

        JsonObject Mr(int iid) => Mrs.SingleOrDefault(m => (int)m["iid"]! == iid) ?? throw new StangentException("not_found", $"no MR !{iid}", ExitCodes.NotFound);

        public JsonNode Get(string path)
        {
            var bare = path.Split('?')[0];
            var q = Query(path);
            Assert.StartsWith($"projects/{Id}", bare);   // the project by its encoded path, never a placeholder
            var rest = bare[$"projects/{Id}".Length..].TrimStart('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (rest.Length == 0) return new JsonObject { ["default_branch"] = "dev", ["path_with_namespace"] = Project };
            if (rest is ["merge_requests"])
            {
                IEnumerable<JsonObject> list = Mrs;
                if (q.TryGetValue("state", out var state) && state != "all") list = list.Where(m => (string)m["state"]! == state);
                if (q.TryGetValue("source_branch", out var s)) list = list.Where(m => (string)m["source_branch"]! == s);
                if (q.TryGetValue("target_branch", out var t)) list = list.Where(m => (string)m["target_branch"]! == t);
                if (q.GetValueOrDefault("order_by") == "updated_at") list = list.OrderByDescending(m => (string?)m["updated_at"] ?? "", StringComparer.Ordinal);
                return Page(list, q, m => m.DeepClone());
            }
            if (rest is ["merge_requests", var n] && int.TryParse(n, out var iid)) return Mr(iid).DeepClone();
            if (rest is ["merge_requests", var c, "commits"] && int.TryParse(c, out var ciid))
                return Page(Commits.GetValueOrDefault(ciid) ?? [], q, s => new JsonObject { ["id"] = s });
            if (rest is ["repository", "commits", var commit, "statuses"])
            {
                // GitLab's docs say `ref` defaults to the default branch: a call without it would miss uat's deploy.
                var on = q.GetValueOrDefault("ref") ?? "dev";
                return Page((Statuses.GetValueOrDefault(commit) ?? []).Where(j => (string?)j["ref"] == on), q, j => j.DeepClone());
            }
            throw new StangentException("not_found", $"fake GitLab has no {path}", ExitCodes.NotFound);
        }

        public JsonNode Send(string method, string path, JsonObject body)
        {
            var rest = path.Split('?')[0][$"projects/{Id}".Length..].TrimStart('/').Split('/');
            if (method == "POST" && rest is ["merge_requests"])
            {
                var source = (string)body["source_branch"]!;
                var target = (string)body["target_branch"]!;
                if (Mrs.Any(m => (string)m["source_branch"]! == source && (string)m["target_branch"]! == target && (string)m["state"]! == "opened"))
                    throw new StangentException("gitlab_failed", "Another open merge request already exists for this source branch", ExitCodes.Failed);
                var iid = next++;
                var mr = new JsonObject
                {
                    ["iid"] = iid, ["web_url"] = $"https://gitlab.example.invalid/{Project}/-/merge_requests/{iid}", ["state"] = "opened",
                    ["title"] = (string)body["title"]!, ["description"] = (string)body["description"]!, ["created_at"] = "2026-12-07T09:00:00Z",
                    ["updated_at"] = "2026-12-07T09:00:00Z", ["source_branch"] = source, ["target_branch"] = target,
                    ["sha"] = GitIn(remote, "rev-parse", "refs/heads/" + source), ["remove_source_branch"] = (bool?)body["remove_source_branch"],
                    ["merged_at"] = null, ["merge_user"] = null, ["merge_commit_sha"] = null, ["squash_commit_sha"] = null,
                };
                Mrs.Add(mr);
                return mr.DeepClone();
            }
            if (method == "PUT" && rest is ["merge_requests", var n] && int.TryParse(n, out var eiid))
            {
                var mr = Mr(eiid);
                foreach (var (k, v) in body)
                    if (k == "state_event")
                    {
                        // GitLab answers 200 and leaves the MR closed when it can't reopen it (its source branch gone).
                        var branchThere = GitIn(remote, "for-each-ref", "refs/heads/" + (string)mr["source_branch"]!).Length > 0;
                        mr["state"] = (string?)v == "reopen" && branchThere ? "opened" : "closed";
                    }
                    else mr[k] = v?.DeepClone();
                return mr.DeepClone();
            }
            throw new StangentException("not_found", $"fake GitLab has no {method} {path}", ExitCodes.NotFound);
        }
    }
}
