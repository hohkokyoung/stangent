using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Graph;
using Stangent.Tickets.Review;

namespace Stangent.Core.Tests;

/// <summary>D565 (amending D564 (1)): one map, of the base's tip (`main` as it is now), kept in a checkout outside the repo,
/// moved when the tip moves and reused while it stays; a PR is laid on top as a diff and never goes into it; a ⚠ only when
/// `main` changed the PR's own files between where the PR started and the commit an input was made at.</summary>
public class PrMapTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-prmap-").FullName;
    readonly string maps = Directory.CreateTempSubdirectory("stangent-prmap-maps-").FullName;
    readonly List<(string Root, string Head, bool HadGraph)> builds = [];

    public void Dispose()
    {
        foreach (var d in new[] { root, maps })
            try { Directory.Delete(d, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    string Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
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

    string Commit(string message)
    {
        Git("add", "-A");
        Git("-c", "user.name=Dev", "-c", "user.email=dev@example.com", "commit", "-q", "-m", message);
        return Stangent.Graph.Git.Head(root);
    }

    StangentRepo Repo()
    {
        Git("init", "-q");
        Write("stangent.yaml", "version: 1\n");
        Write("global.json", "{ \"sdk\": { \"version\": \"10.0.402\" } }\n");
        Write("src/App/Orders.cs", "class Orders {\n  int Total() => 1;\n}\n");
        Write("src/App/Api.cs", "class Api {\n  void Post() { }\n}\n");
        Commit("base");
        Git("branch", "-M", "main");
        return StangentRepo.Discover(root);
    }

    /// <summary>Stands in for the graph build and `flows build`: records where it ran, at which commit, and whether a graph was
    /// already there to start from; leaves a graph and a flows index made at that commit.</summary>
    CodeGraph Build(StangentRepo checkout, TextWriter log)
    {
        var head = Stangent.Graph.Git.Head(checkout.Root);
        var graphPath = GraphStore.PathFor(checkout);
        builds.Add((checkout.Root, head, File.Exists(graphPath)));
        var graph = new CodeGraph { Commit = head };
        GraphStore.Save(graph, graphPath);
        var index = Path.Combine(checkout.Root, "specs", "flows", "index.json");
        Directory.CreateDirectory(Path.GetDirectoryName(index)!);
        File.WriteAllText(index, new JsonObject { ["commit"] = head, ["flows"] = new JsonArray() }.ToJsonString());
        return graph;
    }

    /// <summary>The map, its lock let go at once (the CLI holds it through the review).</summary>
    PrMap.Map Ensure(StangentRepo repo, string baseRef = "main")
    {
        var map = PrMap.Ensure(repo, baseRef, Build, TextWriter.Null, maps);
        map.Dispose();
        return map;
    }

    [Fact]
    public void The_map_is_built_in_a_checkout_of_the_bases_tip_outside_the_repo()
    {
        var repo = Repo();
        var tip = Stangent.Graph.Git.Head(root);
        var map = Ensure(repo);
        Assert.Equal(tip, map.Commit);
        Assert.Equal(tip, map.Graph.Commit);
        Assert.Equal("main", map.Ref);
        Assert.True(map.Built);
        Assert.StartsWith(Path.GetFullPath(maps), Path.GetFullPath(map.Root), StringComparison.Ordinal);
        Assert.False(Path.GetFullPath(map.Root).StartsWith(Path.GetFullPath(root), StringComparison.Ordinal));
        Assert.Equal(tip, Stangent.Graph.Git.Head(map.Root));
        Assert.Single(builds);
        // The repo's own map is untouched: building the review's map never replaces the developer's.
        Assert.False(File.Exists(Path.Combine(root, ".stangent", "graph.sqlite")));
    }

    [Fact]
    public void The_map_is_reused_while_main_stays_and_moved_forward_when_main_moves()
    {
        var repo = Repo();
        Ensure(repo);
        var again = Ensure(repo);
        Assert.False(again.Built);
        Assert.Single(builds);

        Write("src/App/Api.cs", "class Api {\n  void Post() { Log(); }\n}\n");
        var tip = Commit("main moves on");
        var moved = Ensure(repo);
        Assert.True(moved.Built);
        Assert.Equal(tip, moved.Commit);
        Assert.Equal(tip, Stangent.Graph.Git.Head(moved.Root));
        Assert.Equal(2, builds.Count);
        // The same checkout, moved: the build starts from the map it already had (only changed projects are read again).
        Assert.Equal(builds[0].Root, builds[1].Root);
        Assert.True(builds[1].HadGraph);
    }

    [Fact]
    public void The_first_build_starts_from_the_repos_own_map_when_there_is_one()
    {
        var repo = Repo();
        GraphStore.Save(new CodeGraph { Commit = "an older commit" }, GraphStore.PathFor(repo));
        Ensure(repo);
        Assert.True(builds[0].HadGraph);
    }

    [Fact]
    public void Settings_the_tip_does_not_track_or_the_repo_edited_locally_are_carried_into_the_checkout()
    {
        var repo = Repo();
        // Bench clones keep these untracked, or edited for the machine's SDK (Sonarr's global.json).
        Write("specs/areas.yaml", "areas:\n- name: 'Orders'\n");
        Write("global.json", "{ \"sdk\": { \"version\": \"10.0.100\", \"rollForward\": \"latestFeature\" } }\n");
        var map = Ensure(repo);
        Assert.Equal(File.ReadAllText(Path.Combine(root, "specs/areas.yaml")), File.ReadAllText(Path.Combine(map.Root, "specs/areas.yaml")));
        Assert.Contains("10.0.100", File.ReadAllText(Path.Combine(map.Root, "global.json")), StringComparison.Ordinal);
        // A tracked file the repo didn't edit stays as the tip has it.
        Assert.Equal("version: 1\n", File.ReadAllText(Path.Combine(map.Root, "stangent.yaml")));
    }

    [Fact]
    public void The_prs_own_changes_never_go_into_the_map()
    {
        var repo = Repo();
        var tip = Stangent.Graph.Git.Head(root);
        Git("checkout", "-q", "-b", "alice");
        Write("src/App/Orders.cs", "class Orders {\n  int Total() => 2;\n}\n");
        Commit("alice's change");
        Write("src/App/Orders.cs", "class Orders {\n  int Total() => 3;\n}\n");   // and an uncommitted edit on top
        var map = Ensure(repo);
        Assert.Equal(tip, map.Commit);
        Assert.Contains("=> 1", File.ReadAllText(Path.Combine(map.Root, "src/App/Orders.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void A_checkout_removed_by_hand_is_made_again()
    {
        var repo = Repo();
        var first = Ensure(repo);
        Directory.Delete(first.Root, recursive: true);
        var again = Ensure(repo);
        Assert.True(again.Built);
        Assert.True(File.Exists(Path.Combine(again.Root, "src/App/Orders.cs")));
    }

    [Fact]
    public void A_base_that_is_not_a_commit_is_refused()
    {
        var repo = Repo();
        var e = Assert.Throws<StangentException>(() => Ensure(repo, "no-such-branch"));
        Assert.Contains("no-such-branch", e.Message, StringComparison.Ordinal);
        Assert.Empty(builds);
    }

    [Fact]
    public void The_maps_folder_is_outside_the_repo_and_can_be_pointed_elsewhere()
    {
        Repo();
        var dir = PrMap.DirFor(root);
        Assert.False(Path.GetFullPath(dir).StartsWith(Path.GetFullPath(root), StringComparison.Ordinal));
        Assert.Equal(dir, PrMap.DirFor(root));
        // A folder given (STANGENT_MAP_DIR) still holds one map per repo (fresh check: two repos sharing it clashed).
        var other = Directory.CreateTempSubdirectory("stangent-prmap-other-").FullName;
        try
        {
            Stangent.Graph.Git.Run(other, "init -q");
            Assert.StartsWith(Path.GetFullPath(maps), PrMap.DirFor(root, maps), StringComparison.Ordinal);
            Assert.NotEqual(PrMap.DirFor(root, maps), PrMap.DirFor(other, maps));
        }
        finally { Directory.Delete(other, recursive: true); }
    }

    // ---- the fresh check's findings (D61, 2026-12-02) ---------------------------------------------------------------------

    [Fact]
    public void A_stangent_root_below_the_git_top_is_the_maps_root_in_the_checkout_too()
    {
        Git("init", "-q");
        Write("README.md", "top\n");
        Write("app/stangent.yaml", "version: 1\n");
        Write("app/global.json", "{ \"sdk\": { \"version\": \"10.0.402\" } }\n");
        Write("app/src/Orders.cs", "class Orders { }\n");
        Commit("base");
        Git("branch", "-M", "main");
        Write("app/global.json", "{ \"sdk\": { \"version\": \"10.0.100\" } }\n");   // edited for this machine
        Write("app/specs/areas.yaml", "areas:\n- name: 'Orders'\n");                    // untracked
        var map = PrMap.Ensure(StangentRepo.Discover(Path.Combine(root, "app")), "main", Build, TextWriter.Null, maps);
        map.Dispose();
        Assert.Equal("app", Path.GetFileName(map.Root));
        Assert.Equal(map.Root, Assert.Single(builds).Root);
        Assert.True(File.Exists(Path.Combine(map.Root, "src/Orders.cs")));
        Assert.Contains("10.0.100", File.ReadAllText(Path.Combine(map.Root, "global.json")), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(map.Root, "specs/areas.yaml")));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(map.Root)!, "specs/areas.yaml")));
    }

    [Fact]
    public void Below_the_git_top_the_prs_files_are_matched_by_the_stangent_roots_paths()
    {
        Git("init", "-q");
        Write("app/stangent.yaml", "version: 1\n");
        Write("app/src/Orders.cs", "class Orders { }\n");
        var start = Commit("base");
        Write("app/src/Orders.cs", "class Orders { int x; }\n");
        var tip = Commit("main edits it");
        var app = Path.Combine(root, "app");
        Assert.Single(PrReview.Stale(app, start, "main", ["src/Orders.cs"], [new("map", tip)]).Lines);
    }

    [Fact]
    public async Task The_map_stays_locked_until_the_review_lets_it_go()
    {
        var token = TestContext.Current.CancellationToken;
        var repo = Repo();
        var first = PrMap.Ensure(repo, "main", Build, TextWriter.Null, maps);
        var second = Task.Run(() => PrMap.Ensure(repo, "main", Build, TextWriter.Null, maps), token);
        Assert.NotSame(second, await Task.WhenAny(second, Task.Delay(1500, token)));
        first.Dispose();
        Assert.Same(second, await Task.WhenAny(second, Task.Delay(10_000, token)));
        (await second).Dispose();
    }

    [Fact]
    public void A_map_whose_flows_are_missing_or_of_another_commit_is_built_again()
    {
        var repo = Repo();
        var first = Ensure(repo);
        File.Delete(Path.Combine(first.Root, "specs", "flows", "index.json"));
        Assert.True(Ensure(repo).Built);
        File.WriteAllText(Path.Combine(first.Root, "specs", "flows", "index.json"), new JsonObject { ["commit"] = "an older commit", ["flows"] = new JsonArray() }.ToJsonString());
        Assert.True(Ensure(repo).Built);
        Assert.False(Ensure(repo).Built);
    }

    [Fact]
    public void A_setting_changed_or_reverted_in_the_repo_is_put_right_in_the_checkout_and_builds_again()
    {
        var repo = Repo();
        Write("global.json", "{ \"sdk\": { \"version\": \"10.0.100\" } }\n");
        var edited = Ensure(repo);
        Assert.Contains("10.0.100", File.ReadAllText(Path.Combine(edited.Root, "global.json")), StringComparison.Ordinal);
        Git("checkout", "--", "global.json");
        var reverted = Ensure(repo);
        Assert.True(reverted.Built);
        Assert.Contains("10.0.402", File.ReadAllText(Path.Combine(reverted.Root, "global.json")), StringComparison.Ordinal);
        Write("specs/areas.yaml", "areas:\n- name: 'Orders'\n");
        Assert.True(Ensure(repo).Built);
        File.Delete(Path.Combine(root, "specs/areas.yaml"));
        var removed = Ensure(repo);
        Assert.True(removed.Built);
        Assert.False(File.Exists(Path.Combine(removed.Root, "specs/areas.yaml")));
        Assert.False(Ensure(repo).Built);
    }

    [Fact]
    public void A_checkout_of_another_repo_in_the_folder_is_made_again_for_this_one()
    {
        var repo = Repo();
        var other = Directory.CreateTempSubdirectory("stangent-prmap-other-").FullName;
        try
        {
            var psi = (string a) => Stangent.Graph.Git.Run(other, a);
            psi("init -q");
            File.WriteAllText(Path.Combine(other, "stangent.yaml"), "version: 1\n");
            psi("add -A");
            psi("-c user.name=Dev -c user.email=dev@example.com commit -q -m other");
            psi("branch -M main");
            PrMap.Ensure(StangentRepo.Discover(other), "main", Build, TextWriter.Null, maps).Dispose();
            var map = Ensure(repo);
            Assert.True(File.Exists(Path.Combine(map.Root, "src/App/Orders.cs")));
            Assert.Equal(Stangent.Graph.Git.Head(root), map.Commit);
        }
        finally { try { Directory.Delete(other, recursive: true); } catch (IOException) { } }
    }

    [Fact]
    public void A_file_with_a_non_ascii_name_that_main_changed_is_named()
    {
        Repo();
        Write("src/App/Données.cs", "class D { }\n");
        var start = Commit("a file with an accent");
        Write("src/App/Données.cs", "class D { int x; }\n");
        var tip = Commit("main edits it");
        var (lines, _) = PrReview.Stale(root, start, "main", ["src/App/Données.cs"], [new("map", tip)]);
        Assert.Contains("`src/App/Données.cs`", Assert.Single(lines), StringComparison.Ordinal);
    }

    // ---- the ⚠ only when main changed the PR's own files (D565 (3)) --------------------------------------------------------

    [Fact]
    public void No_warning_when_main_moved_but_not_on_the_prs_files()
    {
        Repo();
        var start = Stangent.Graph.Git.Head(root);
        Write("src/App/Api.cs", "class Api {\n  void Post() { Log(); }\n}\n");
        var tip = Commit("main moves on, elsewhere");
        var (lines, inputs) = PrReview.Stale(root, start, "main", ["src/App/Orders.cs"], [new("map", tip), new("flows", tip)]);
        Assert.Empty(lines);
        Assert.Empty(inputs);
    }

    [Fact]
    public void Main_changing_the_prs_own_file_since_it_started_is_named_once_with_what_to_do()
    {
        Repo();
        var start = Stangent.Graph.Git.Head(root);
        Write("src/App/Orders.cs", "// moved down\nclass Orders {\n  int Total() => 1;\n}\n");
        var tip = Commit("main edits Orders.cs");
        var (lines, inputs) = PrReview.Stale(root, start, "main", ["src/App/Orders.cs", "src/App/New.cs"], [new("map", tip), new("flows", tip)]);
        var line = Assert.Single(lines);
        Assert.StartsWith("`main` changed `src/App/Orders.cs` since this PR started", line, StringComparison.Ordinal);
        Assert.Contains("the code map and the app's flows are of `main` at " + tip[..10], line, StringComparison.Ordinal);
        Assert.Contains("rebase", line, StringComparison.Ordinal);
        var input = Assert.IsType<JsonObject>(Assert.Single(inputs));
        Assert.Equal("ahead", (string?)input["when"]);
        Assert.Equal(["map", "flows"], input["inputs"]!.AsArray().Select(x => (string)x!));
        Assert.Equal(["src/App/Orders.cs"], input["files"]!.AsArray().Select(x => (string)x!));
        var warn = PrReview.StaleWarning(inputs)!;
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.StartsWith("⚠ `main` changed `Orders.cs` since this PR started", warn, StringComparison.Ordinal);
        Assert.Contains("**Where it runs**", warn, StringComparison.Ordinal);
        Assert.Contains("**What could break**", warn, StringComparison.Ordinal);
        Assert.Contains("rebase", warn, StringComparison.Ordinal);
    }

    [Fact]
    public void Coverage_recorded_before_the_prs_file_last_changed_warns_only_on_tests()
    {
        Repo();
        var recorded = Stangent.Graph.Git.Head(root);
        Write("src/App/Orders.cs", "class Orders {\n  int Total() => 5;\n}\n");
        var start = Commit("Orders.cs changes after coverage was recorded");
        var (lines, inputs) = PrReview.Stale(root, start, "main", ["src/App/Orders.cs"], [new("coverage", recorded)]);
        Assert.StartsWith($"{PrReview.StaleCoverage}{recorded[..10]}, before `src/App/Orders.cs` last changed", Assert.Single(lines), StringComparison.Ordinal);
        var warn = PrReview.StaleWarning(inputs)!;
        Assert.Contains("**Tests**", warn, StringComparison.Ordinal);
        Assert.DoesNotContain("**What could break**", warn, StringComparison.Ordinal);
        Assert.DoesNotContain("rebase", warn, StringComparison.Ordinal);

        // Recorded before the PR started, but on files the PR doesn't change: nothing.
        Assert.Empty(PrReview.Stale(root, start, "main", ["src/App/Api.cs"], [new("coverage", recorded)]).Lines);
    }

    [Fact]
    public void An_input_made_on_a_commit_off_the_base_never_says_rebase()
    {
        // Found on the Sonarr bench (2026-12-02): coverage recorded at a later commit the base doesn't hold read "`base` changed
        // … rebase", which can't help; it was made somewhere else, so the review says that.
        Repo();
        var start = Stangent.Graph.Git.Head(root);
        Git("checkout", "-q", "-b", "elsewhere");
        Write("src/App/Orders.cs", "class Orders {\n  int Total() => 9;\n}\n");
        var other = Commit("a commit main doesn't have");
        Git("checkout", "-q", "main");
        var (lines, inputs) = PrReview.Stale(root, start, "main", ["src/App/Orders.cs"], [new("coverage", other)]);
        var line = Assert.Single(lines);
        Assert.StartsWith($"{PrReview.StaleCoverage}{other[..10]}, a commit not on `main`, where `src/App/Orders.cs` differs", line, StringComparison.Ordinal);
        Assert.DoesNotContain("rebase", line, StringComparison.Ordinal);
        Assert.Equal("elsewhere", (string?)inputs.Single()!["when"]);
        var warn = PrReview.StaleWarning(inputs)!;
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.StartsWith("⚠ Test coverage was made on a commit not on `main`, where `Orders.cs` differs, so **Tests** may be off.", warn, StringComparison.Ordinal);
    }

    [Fact]
    public void A_long_list_of_files_names_three_and_counts_the_rest()
    {
        Repo();
        var start = Stangent.Graph.Git.Head(root);
        var files = Enumerable.Range(1, 5).Select(i => $"src/App/F{i}.cs").ToList();
        foreach (var f in files) Write(f, "class F { }\n");
        var tip = Commit("main adds five files the PR also adds");
        var (lines, inputs) = PrReview.Stale(root, start, "main", files, [new("map", tip)]);
        Assert.Contains("`src/App/F1.cs`, `src/App/F2.cs`, `src/App/F3.cs` and 2 more files", Assert.Single(lines), StringComparison.Ordinal);
        Assert.Equal(5, inputs.Single()!["files"]!.AsArray().Count);
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.Contains("`F1.cs`, `F2.cs`, `F3.cs` and 2 more files", PrReview.StaleWarning(inputs)!, StringComparison.Ordinal);
    }

    [Fact]
    public void An_input_made_at_a_commit_the_repo_does_not_have_says_so()
    {
        Repo();
        var start = Stangent.Graph.Git.Head(root);
        var (lines, inputs) = PrReview.Stale(root, start, "main", ["src/App/Orders.cs"], [new("map", "0123456789abcdef0123456789abcdef01234567")]);
        Assert.StartsWith($"{PrReview.StaleMap}0123456789, a commit this repo doesn't have", Assert.Single(lines), StringComparison.Ordinal);
        Assert.Equal("unknown", (string?)inputs.Single()!["when"]);
        Assert.NotNull(PrReview.StaleWarning(inputs));
    }

    [Fact]
    public void An_input_at_the_prs_start_or_with_no_commit_is_never_stale()
    {
        Repo();
        var start = Stangent.Graph.Git.Head(root);
        Assert.Empty(PrReview.Stale(root, start, "main", ["src/App/Orders.cs"], [new("map", start), new("coverage", "")]).Lines);
    }

    [Fact]
    public void The_review_compares_with_the_other_open_prs_it_is_given_and_says_when_it_was_given_none()
    {
        var repo = Repo();
        var tip = Stangent.Graph.Git.Head(root);
        Git("checkout", "-q", "-b", "alice");
        Write("src/App/Orders.cs", "class Orders {\n  int Total() => 2;\n}\n");
        var head = Commit("alice's change");
        var bob = new PrOthers.Other(14, "Bob's", false, [new("src/App/Orders.cs", "src/App/Orders.cs", "@@ -3,1 +3,1 @@\n-}\n+} // end")]);
        var r = PrReview.Run(repo, new CodeGraph { Commit = tip }, "main", head, new PrReview.Options(OtherPrs: () => [bob]));
        var pr = Assert.IsType<JsonObject>(Assert.Single(r["otherPrs"]!["prs"]!.AsArray()));
        Assert.Equal(14, (int)pr["number"]!);
        Assert.Equal("sameFile", (string?)pr["overlaps"]![0]!["kind"]);
        var alone = PrReview.Run(repo, new CodeGraph { Commit = tip }, "main", head);
        Assert.False((bool)alone["otherPrs"]!["checkedPrs"]!);
        Assert.Contains("--pr N --post", (string)alone["otherPrs"]!["why"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void Another_prs_lines_are_moved_to_the_maps_commit_by_git()
    {
        Repo();
        var theirBase = Stangent.Graph.Git.Head(root);
        Write("src/App/Orders.cs", "// one\n// two\nclass Orders {\n  int Total() => 1;\n}\n");
        var tip = Commit("main adds two lines above Total");
        var shift = PrOthers.Shifter(root, tip);
        Assert.Equal(4, shift(theirBase, "src/App/Orders.cs", 2));   // Total's line, two lower now
        Assert.Equal(2, shift(theirBase, "src/App/Api.cs", 2));      // a file main didn't touch
        Assert.Equal(2, shift(null, "src/App/Orders.cs", 2));        // no base known: as it is
        Write("src/App/Orders.cs", "// one\n// two\nclass Orders {\n  int Total() => 7;\n}\n");
        var edited = Commit("main edits Total's line");
        Assert.Null(PrOthers.Shifter(root, edited)(tip, "src/App/Orders.cs", 4));
    }

    [Fact]
    public void Github_failing_while_reading_other_prs_never_fails_the_review()
    {
        var repo = Repo();
        var tip = Stangent.Graph.Git.Head(root);
        Git("checkout", "-q", "-b", "alice");
        Write("src/App/Orders.cs", "class Orders {\n  int Total() => 2;\n}\n");
        var head = Commit("alice's change");
        var r = PrReview.Run(repo, new CodeGraph { Commit = tip }, "main", head,
            new PrReview.Options(OtherPrs: () => throw new StangentException("github_failed", "`gh api` took longer than 60 s.", ExitCodes.Failed)));
        Assert.False((bool)r["otherPrs"]!["checkedPrs"]!);
        Assert.Contains("couldn't read them from GitHub", (string)r["otherPrs"]!["why"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void The_review_says_which_main_it_was_reviewed_against()
    {
        var repo = Repo();
        var tip = Stangent.Graph.Git.Head(root);
        Git("checkout", "-q", "-b", "alice");
        Write("src/App/Orders.cs", "class Orders {\n  int Total() => 2;\n}\n");
        var head = Commit("alice's change");
        var r = PrReview.Run(repo, new CodeGraph { Commit = tip }, "main", head);
        Assert.Equal("main", (string?)r["reviewedAgainst"]!["ref"]);
        Assert.Equal(tip, (string?)r["reviewedAgainst"]!["commit"]);
        Assert.Contains($"Reviewed against `main` at {tip[..10]}.", PrReview.Markdown(r), StringComparison.Ordinal);
        Assert.Empty(r["staleInputs"]!.AsArray());
        // A base given as a commit names no branch: "Reviewed against the code at X", never the commit twice (bench run).
        var bySha = PrReview.Run(repo, new CodeGraph { Commit = tip }, tip[..10], head);
        Assert.Null((string?)bySha["reviewedAgainst"]!["ref"]);
        Assert.Contains($"Reviewed against the code at {tip[..10]}.", PrReview.Markdown(bySha), StringComparison.Ordinal);
        // A commit written another way (the bench's `<head>^`) names no branch either (scratch reposts, 2026-12-02).
        Assert.Null((string?)PrReview.Run(repo, new CodeGraph { Commit = tip }, "main~0", head)["reviewedAgainst"]!["ref"]);
    }
}
