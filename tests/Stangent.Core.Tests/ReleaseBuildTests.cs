using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Core.State;
using Stangent.Tickets.Proof;
using Stangent.Tickets.Release;

namespace Stangent.Core.Tests;

/// <summary>
/// Phase 7b bar 2 (D630): `release build`, `continue` and `drop` on a scripted <c>main</c>/<c>uat</c>/<c>dev</c> repo with a
/// pushed remote. Four planted conflicts, one per choice, each a different kind: with a hotfix already on <c>uat</c>, with a
/// ticket the release leaves out, with an earlier commit of the release, and with a second hotfix. Then a separate prod branch
/// copying the uat branch, where a conflict comes back and is settled differently, which the prod check must name.
/// </summary>
public sealed class ReleaseBuildTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-release-build-").FullName;
    readonly string remote = Directory.CreateTempSubdirectory("stangent-release-remote-").FullName;
    readonly Dictionary<string, string> sha = [];
    readonly List<(string Target, string Branch)> reviewed = [];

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

    static string Price(int value) => $"# prices\ncurrency = EUR\nprice = {value}\ntax = 20\nend\n";

    static string Config(string mode, int level) => $"mode = {mode}\none\ntwo\nthree\nfour\nfive\nsix\nlevel = {level}\nseven\n";

    static string Notes(string second) => $"notes\n{second}\nline three\n";

    /// <summary>main: the shop. uat: two hotfixes dev lacks (PROJ-30 on the price, PROJ-31 on the mode). dev: eight commits,
    /// PROJ-9's left out of the release. Everything pushed to a bare remote.</summary>
    void Script()
    {
        Git("init", "-q", "-b", "main");
        Git("config", "user.name", "Dev");
        Git("config", "user.email", "dev@example.invalid");
        Git("config", "commit.gpgsign", "false");
        Write(".gitignore", ".stangent/\n");
        Write("stangent.yaml", "version: 1\nci:\n  testCommand: sh test.sh\nrelease:\n  branches: separate\n  services:\n    - name: shop\n      folders: [App]\n");
        // The suite: the branch must hold the released price, PROJ-6's level, PROJ-1's second version and uat's mode.
        Write("test.sh", "grep -q 'price = 15' App/Price.txt && grep -q 'level = 2' App/Config.txt && grep -q 'feature one v2' App/Feature1.txt && grep -q 'mode = b' App/Config.txt\n");
        Write("App/Price.txt", Price(10));
        Write("App/Config.txt", Config("a", 1));
        Write("App/Notes.txt", Notes("line two"));
        Commit("base", "Initial shop");
        Git("branch", "uat");
        Git("checkout", "-q", "-b", "dev");

        Write("App/Feature1.txt", "feature one v1\n");
        Commit("p1a", "PROJ-1: feature one");
        Write("App/Notes2.txt", "header\n");
        Commit("p3a", "PROJ-3: a second notes file");
        Write("App/Price.txt", Price(11));
        Commit("p2", "PROJ-2: price to 11");
        Write("App/Notes.txt", Notes("line two, reworded"));
        Commit("p9", "PROJ-9: reword the notes");
        Write("App/Notes.txt", Notes("line two, for PROJ-3"));
        Commit("p3b", "PROJ-3: notes for the feature");
        Write("App/Price.txt", Price(15));
        Commit("p5", "PROJ-5: price to 15");
        Write("App/Config.txt", Config("c", 2));
        Commit("p6", "PROJ-6: mode c and level 2");
        Write("App/Feature1.txt", "feature one v2\n");
        Commit("p1b", "PROJ-1: feature one, second version");

        Git("checkout", "-q", "uat");
        Write("App/Price.txt", Price(12));
        Commit("h30", "Hotfix PROJ-30: price to 12");
        Write("App/Config.txt", Config("b", 1));
        Commit("h31", "Hotfix PROJ-31: mode b");
        Git("checkout", "-q", "dev");

        GitIn(remote, "init", "-q", "--bare");
        Git("remote", "add", "origin", remote);
        Git("push", "-q", "origin", "main", "uat", "dev");
    }

    ReleaseBuild.Hooks Hooks() => new(new ShellRunner(), (target, branch) =>
    {
        reviewed.Add((target, branch));
        return "## Stangent review\n\nPhase 6's review of the branch (stubbed here).\n";
    }, new FixedTime(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero)));

    sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    StangentRepo Repo() => StangentRepo.Discover(root);

    JsonObject Plan(params string[] keys) => ReleasePlan.Run(Repo(), null, new ReleasePlan.Options(keys, "dev", "uat"));

    static readonly DateOnly Day = new(2026, 12, 5);

    static JsonObject Clash(JsonObject result, int file = 0) => result["conflict"]!["files"]![file]!["clashes"]![0]!.AsObject();

    static (int From, int To, int Count) Lines(JsonNode n) => ((int)n["from"]!, (int)n["to"]!, (int)n["count"]!);

    [Fact]
    public void Bar_2_a_conflict_stops_each_choice_carries_on_and_the_prod_branch_names_what_differs_from_uat()
    {
        Script();
        var remoteBefore = Git("ls-remote", "origin");
        var repo = Repo();
        var plan = Plan("PROJ-1", "PROJ-2", "PROJ-3", "PROJ-5", "PROJ-6");
        Assert.Equal(["PROJ-9"], plan["leftOut"]!.AsArray().Select(g => (string)g!["key"]!));

        // 1. PROJ-2's price clashes with uat's hotfix: stopped, nothing pushed, the summary by code.
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", plan, Date: Day), Hooks());
        Assert.Equal("stopped", (string)r["state"]!);
        Assert.Equal("release/uat-2026-12-05", (string)r["branch"]!);
        Assert.False((bool)r["pushed"]!);
        Assert.Equal(remoteBefore, Git("ls-remote", "origin"));
        Assert.Equal((sha["p2"], "PROJ-2"), ((string)r["conflict"]!["from"]!, (string)r["conflict"]!["tickets"]![0]!));
        Assert.Equal("App/Price.txt", (string)r["conflict"]!["files"]![0]!["path"]!);
        var clash = Clash(r);
        Assert.Equal((3, 3, 1), Lines(clash["branch"]!));
        Assert.Equal((3, 3, 1), Lines(clash["commit"]!));
        Assert.Equal("target", (string)clash["with"]!);
        Assert.Equal((sha["h30"], "PROJ-30"), ((string)clash["last"]!["commit"]!, (string)clash["last"]!["tickets"]![0]!));
        Assert.Equal(["ticket", "target", "drop", "hand"], r["conflict"]!["choices"]!.AsArray().Select(c => (string)c!["choice"]!));
        var summary = (string)r["summary"]!;
        Assert.Contains("**`App/Price.txt`**, line 3 on the branch, line 3 in the commit: with work already on `uat`.", summary, StringComparison.Ordinal);
        Assert.Contains($"last changed by `{sha["h30"][..10]}` \"Hotfix PROJ-30: price to 12\" (PROJ-30)", summary, StringComparison.Ordinal);
        Assert.Contains("stangent release continue --take ticket", summary, StringComparison.Ordinal);
        // The person's checkout is never touched: still on dev, clean.
        Assert.Equal("dev", Git("rev-parse", "--abbrev-ref", "HEAD"));
        Assert.Equal("", Git("status", "--porcelain"));
        var worktree = Path.Combine(root, (string)r["worktree"]!);

        // Choice 4: resolved by hand. A marker left is refused first.
        Assert.Equal("conflict_left", Assert.Throws<StangentException>(() => ReleaseBuild.Continue(repo, null, null, Hooks())).Code);
        File.WriteAllText(Path.Combine(worktree, "App/Price.txt"), Price(13));
        r = ReleaseBuild.Continue(repo, null, null, Hooks());

        // 2. PROJ-3's notes were written on left-out PROJ-9's wording.
        Assert.Equal("stopped", (string)r["state"]!);
        Assert.Equal(sha["p3b"], (string)r["conflict"]!["from"]!);
        clash = Clash(r);
        Assert.Equal("leftOut", (string)clash["with"]!);
        Assert.Equal((sha["p9"], "PROJ-9"), ((string)clash["leftOut"]!["commit"]!, (string)clash["leftOut"]!["tickets"]![0]!));
        Assert.Equal((2, 2, 1), Lines(clash["branch"]!));
        Assert.Equal(sha["base"], (string)clash["last"]!["commit"]!);
        Assert.Contains("which this release leaves out", (string)r["summary"]!, StringComparison.Ordinal);
        // PROJ-3's first commit is already on the branch; dropping PROJ-3 takes it off and keeps PROJ-2's fix.
        Assert.True(File.Exists(Path.Combine(worktree, "App/Notes2.txt")));

        // Choice 3: drop the ticket.
        r = ReleaseBuild.Drop(repo, "PROJ-3", null, null, Hooks());
        Assert.False(File.Exists(Path.Combine(worktree, "App/Notes2.txt")));
        Assert.Equal("PROJ-3", (string)r["droppedNow"]!["key"]!);

        // 3. PROJ-5's price clashes with the hand fix this release made for PROJ-2.
        Assert.Equal("stopped", (string)r["state"]!);
        Assert.Equal(sha["p5"], (string)r["conflict"]!["from"]!);
        clash = Clash(r);
        Assert.Equal("release", (string)clash["with"]!);
        Assert.Equal("PROJ-2", (string)clash["last"]!["tickets"]![0]!);
        Assert.Contains("price = 13", clash["branchText"]!.AsArray().Select(l => (string)l!));

        // Choice 1: the ticket's version.
        r = ReleaseBuild.Continue(repo, null, "ticket", Hooks());

        // 4. PROJ-6's mode clashes with uat's second hotfix; its level line doesn't.
        Assert.Equal("stopped", (string)r["state"]!);
        Assert.Equal(sha["p6"], (string)r["conflict"]!["from"]!);
        clash = Clash(r);
        Assert.Equal(("target", sha["h31"]), ((string)clash["with"]!, (string)clash["last"]!["commit"]!));
        Assert.Equal((1, 1, 1), Lines(clash["branch"]!));

        // Choice 2: the target's version.
        r = ReleaseBuild.Continue(repo, null, "target", Hooks());
        Assert.Equal("built", (string)r["state"]!);
        Assert.Equal(Price(15), File.ReadAllText(Path.Combine(worktree, "App/Price.txt")));
        Assert.Equal(Config("b", 2), File.ReadAllText(Path.Combine(worktree, "App/Config.txt")));

        // Every commit on the branch carries its -x line, once, naming the dev commit it came from; PROJ-3's are gone.
        var branch = "release/uat-2026-12-05";
        var onBranch = Git("rev-list", "--reverse", $"uat..{branch}").Split('\n');
        Assert.Equal(5, onBranch.Length);
        Assert.Equal(new[] { "p1a", "p2", "p5", "p6", "p1b" }.Select(n => sha[n]), onBranch.Select(c => XLine(Git("log", "-1", "--format=%B", c))));
        Assert.All(onBranch, c => Assert.Single(Git("log", "-1", "--format=%B", c).Split('\n'), l => l.StartsWith("(cherry picked from commit ", StringComparison.Ordinal)));
        Assert.DoesNotContain("# Conflicts", Git("log", "--format=%B", $"uat..{branch}"), StringComparison.Ordinal);

        // The release check: the suite's result first, the tickets, the conflicts and their choices, Phase 6's review.
        var check = (string)r["check"]!;
        // Bar 6 (D650): the title names what goes, the summary says what stays and why, held-back tickets get a section.
        Assert.StartsWith("# Release `release/uat-2026-12-05` into `uat`: PROJ-1, PROJ-2, PROJ-5, PROJ-6\n\n✅ **Tests:** Tests on ", check, StringComparison.Ordinal);
        Assert.Contains("passed", check.Split('\n')[2], StringComparison.Ordinal);
        Assert.Contains("- **Not going:** PROJ-3 stays on `dev`: dropped at the conflict on " + sha["p3b"][..10] + "\n", check, StringComparison.Ordinal);
        Assert.Contains("### PROJ-3 (stays on `dev`)\n\n- **Why left out:** dropped at the conflict on " + sha["p3b"][..10] + "\n", check, StringComparison.Ordinal);
        Assert.Contains("1. **Read and merge this MR into `uat`.** It carries PROJ-1, PROJ-2, PROJ-5, PROJ-6 only.", check, StringComparison.Ordinal);
        Assert.Contains("`stangent release plan PROJ-3 --source dev --to uat`", check, StringComparison.Ordinal);
        Assert.Contains("clashed with a ticket this release leaves out** (`" + sha["p9"][..10] + "` (PROJ-9)) in `App/Notes.txt` line 2.\n  - **Decided when the release was built:** the ticket dropped.\n", check, StringComparison.Ordinal);
        Assert.Contains("fixed by hand", check, StringComparison.Ordinal);
        Assert.Contains("## Optional, not part of this release: `uat` → `dev`", check, StringComparison.Ordinal);
        Assert.Contains("This release doesn't move them", check, StringComparison.Ordinal);
        // A review with no headline folds into the details; no decision ids where a team reads.
        Assert.Contains("<details><summary>Stangent review of the branch</summary>\n\n## Stangent review\n\nPhase 6's review of the branch (stubbed here).", check, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"\(D\d+", check);
        Assert.Equal([("uat", branch)], reviewed);

        // The record: JSON under release-record v1, its Markdown made from it.
        Assert.Equal("specs/releases/uat/2026-12-05-local.json", (string)r["record"]!);
        var (json, md) = Record((string)r["record"]!);
        Assert.Empty(SchemaRegistry.Embedded.ValidateDeep(ReleaseRecord.Contract, json.ToJsonString()));
        Assert.Equal(ReleaseRecord.Markdown(json), md);
        Assert.Equal(check, (string)json["mr"]!["description"]!);
        Assert.Equal(["hand", "drop", "ticket", "target"], json["conflicts"]!.AsArray().Select(c => (string)c!["choice"]!));
        Assert.Equal(["target", "leftOut", "release", "target"], json["conflicts"]!.AsArray().Select(c => (string)c!["with"]!));
        Assert.Equal([("PROJ-1", true), ("PROJ-2", true), ("PROJ-3", false), ("PROJ-5", true), ("PROJ-6", true)],
            json["tickets"]!.AsArray().Select(t => ((string)t!["key"]!, (bool)t["in"]!)));
        Assert.Equal(onBranch, json["commits"]!.AsArray().Select(c => (string)c!["commit"]!));
        Assert.Equal(["shop"], json["services"]!.AsArray().Select(s => (string)s!["name"]!));
        Assert.True((bool)json["tests"]!["passed"]!);
        Assert.Equal("unknown", (string)json["deploy"]!["result"]!);
        Assert.Contains("| Tickets | PROJ-1, PROJ-2, PROJ-5, PROJ-6 in; PROJ-3 out |", md, StringComparison.Ordinal);
        Assert.Equal(["stopped", "building", "stopped", "building", "stopped", "building", "stopped", "building", "built"],
            StateChanges.History(root, StateKinds.ReleaseBuild, "release-uat-2026-12-05").Select(m => m.To).Skip(1));

        // Promotion, separate branches: prod copies the tested uat branch's commits. PROJ-2's commit clashes again (prod
        // lacks uat's hotfix PROJ-30), and is settled differently on purpose: 14, where uat tested 13.
        r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("main", Promote: branch, Date: Day), Hooks());
        Assert.Equal(("stopped", "release/main-2026-12-05"), ((string)r["state"]!, (string)r["branch"]!));
        Assert.Equal(onBranch[1], (string)r["conflict"]!["from"]!);
        clash = Clash(r);
        Assert.Equal("leftOut", (string)clash["with"]!);
        Assert.Equal((sha["h30"], "PROJ-30"), ((string)clash["leftOut"]!["commit"]!, (string)clash["leftOut"]!["tickets"]![0]!));
        Assert.Equal(sha["base"], (string)clash["last"]!["commit"]!);
        var prodTree = Path.Combine(root, (string)r["worktree"]!);
        File.WriteAllText(Path.Combine(prodTree, "App/Price.txt"), Price(14));
        r = ReleaseBuild.Continue(repo, "release/main-2026-12-05", null, Hooks());
        Assert.Equal(("stopped", onBranch[2]), ((string)r["state"]!, (string)r["conflict"]!["from"]!));
        r = ReleaseBuild.Continue(repo, "release/main-2026-12-05", "ticket", Hooks());
        Assert.Equal("built", (string)r["state"]!);

        var onProd = Git("rev-list", "--reverse", "main..release/main-2026-12-05").Split('\n');
        Assert.Equal(onBranch, onProd.Select(c => XLine(Git("log", "-1", "--format=%B", c))));
        var (prod, prodMd) = Record((string)r["record"]!);
        Assert.Empty(SchemaRegistry.Embedded.ValidateDeep(ReleaseRecord.Contract, prod.ToJsonString()));
        Assert.Equal(ReleaseRecord.Markdown(prod), prodMd);
        Assert.Equal(("promotion", "specs/releases/uat/2026-12-05-local.json"), ((string)prod["kind"]!, (string)prod["promotes"]!["record"]!));
        Assert.False((bool)prod["promotes"]!["sameAsTested"]!);
        // Exactly one difference: PROJ-2's fix. PROJ-5's commit removes another line on prod but adds the same one: the same.
        var difference = prod["promotes"]!["differences"]!.AsArray().Single()!;
        Assert.Equal((onBranch[1], "differs", "PROJ-2"), ((string)difference["from"]!, (string)difference["what"]!, (string)difference["tickets"]![0]!));
        Assert.Equal(("App/Price.txt", "price = 13", "price = 14"),
            ((string)difference["files"]![0]!["path"]!, (string)difference["files"]![0]!["tested"]![0]!, (string)difference["files"]![0]!["here"]![0]!));
        var prodCheck = (string)prod["mr"]!["description"]!;
        Assert.Contains("`App/Price.txt`: tested adds `price = 13`, this branch adds `price = 14`.", prodCheck, StringComparison.Ordinal);
        // Prod lacks uat's mode hotfix, so the suite fails there: it leads the check and stops nothing (D619).
        Assert.StartsWith("# Release `release/main-2026-12-05` into `main`: ", prodCheck, StringComparison.Ordinal);
        Assert.StartsWith("❌ **Tests:**", prodCheck.Split('\n')[2], StringComparison.Ordinal);
        // Bar 6 (D650): a failed suite comes first in what to do next; a promotion that differs says so in its summary.
        Assert.Contains("1. **Fix the failing tests first:** the branch isn't ready to merge.\n2. **Read and merge this MR into `main`.**", prodCheck, StringComparison.Ordinal);
        Assert.Contains("- **Against what was tested:** ⚠ 1 difference(s) from what was tested on `release/uat-2026-12-05`: below\n", prodCheck, StringComparison.Ordinal);
        Assert.False((bool)prod["tests"]!["passed"]!);

        // Nothing was pushed, and the person's checkout is as it was.
        Assert.Equal(remoteBefore, Git("ls-remote", "origin"));
        Assert.Equal("dev", Git("rev-parse", "--abbrev-ref", "HEAD"));
        Assert.Equal("?? specs/", Git("status", "--porcelain"));
    }

    [Fact]
    public void A_dependency_finding_needs_a_choice_before_anything_is_made_and_a_held_ticket_is_left_out_with_why()
    {
        Script();
        var repo = Repo();
        var plan = Plan("PROJ-1", "PROJ-5");
        plan["dependencies"]!["findings"]!.AsArray().Add(new JsonObject
        {
            ["ticket"] = "PROJ-5", ["needs"] = "PROJ-2", ["kind"] = "changed", ["to"] = new JsonObject { ["name"] = "price" },
        });
        var e = Assert.Throws<StangentException>(() => ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", plan, Date: Day), Hooks()));
        Assert.Equal("decision_needed", e.Code);
        Assert.Equal(["PROJ-5 needs PROJ-2 (changed): price"], e.Details);
        Assert.Equal("", Git("branch", "--list", "release/*"));

        // Held back: its commit isn't picked, the ticket is out with the person's words, the finding's choice recorded.
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", plan, Hold: new Dictionary<string, string> { ["PROJ-5"] = "waits for PROJ-2" }, Date: Day), Hooks());
        Assert.Equal("built", (string)r["state"]!);
        var (json, _) = Record((string)r["record"]!);
        Assert.Equal([sha["p1a"], sha["p1b"]], json["commits"]!.AsArray().Select(c => (string)c!["from"]!));
        Assert.Equal("held back: waits for PROJ-2", (string)json["tickets"]![1]!["why"]!);
        Assert.Equal(("hold", "waits for PROJ-2"), ((string)json["decisions"]![0]!["choice"]!, (string)json["decisions"]![0]!["why"]!));
        // A second build of the same branch is refused, never moved.
        Assert.Equal("branch_exists", Assert.Throws<StangentException>(() =>
            ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", plan, Hold: new Dictionary<string, string> { ["PROJ-5"] = "x" }, Date: Day), Hooks())).Code);
    }

    [Fact]
    public void Shared_branches_cut_one_branch_from_prod_and_a_promotion_builds_nothing()
    {
        Script();
        var repo = Repo();
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", Plan("PROJ-1"), Branches: "shared", Date: Day), Hooks());
        Assert.Equal(("built", "release/2026-12-05"), ((string)r["state"]!, (string)r["branch"]!));
        var (json, _) = Record((string)r["record"]!);
        Assert.Equal(sha["base"], (string)json["branch"]!["base"]!);   // main's tip, not uat's (D617 (1))
        Assert.Contains("Cut from `main` at `" + sha["base"][..10] + "`", (string)r["check"]!, StringComparison.Ordinal);
        Assert.Equal("usage", Assert.Throws<StangentException>(() =>
            ReleaseBuild.Start(repo, new ReleaseBuild.Options("main", Promote: "release/2026-12-05", Branches: "shared", Date: Day), Hooks())).Code);
    }

    /// <summary>The fresh check's faults, planted (D633): a CRLF file with a byte-order mark, lines the target deleted, a hand fix
    /// holding a Markdown heading's underline, a failing commit hook, and a promotion holding a ticket back.</summary>
    [Fact]
    public void Crlf_and_bom_files_deleted_lines_markdown_underlines_hooks_and_a_held_promotion()
    {
        Git("init", "-q", "-b", "main");
        Git("config", "user.name", "Dev");
        Git("config", "user.email", "dev@example.invalid");
        Git("config", "commit.gpgsign", "false");
        Write(".gitignore", ".stangent/\n");
        Write("stangent.yaml", "version: 1\nci:\n  testCommand: \"true\"\nrelease:\n  branches: separate\n");
        var bom = new byte[] { 0xEF, 0xBB, 0xBF };
        byte[] Crlf(string second) => [.. bom, .. System.Text.Encoding.UTF8.GetBytes($"namespace App;\r\n// {second}\r\npublic class Crlf {{ }}\r\n")];
        File.WriteAllBytes(Path.Combine(root, "Crlf.cs"), Crlf("one"));
        Write("Lines.txt", "a\nb\nthe old rule\nc\nd\n");
        Write("README.md", "Shop\n====\n\nTeh shop.\n");
        Commit("base", "Initial");
        Git("branch", "uat");
        Git("checkout", "-q", "-b", "dev");
        File.WriteAllBytes(Path.Combine(root, "Crlf.cs"), Crlf("two, PROJ-2"));
        Commit("p2", "PROJ-2: crlf");
        Write("Lines.txt", "a\nb\nthe new rule\nc\nd\n");
        Commit("p3", "PROJ-3: the rule");
        Write("README.md", "Shop\n====\n\nThe shop.\n");
        Commit("p4", "PROJ-4: readme");
        Write("Six.txt", "six\n");
        Commit("p6", "PROJ-6: six");
        Git("checkout", "-q", "uat");
        File.WriteAllBytes(Path.Combine(root, "Crlf.cs"), Crlf("hotfix"));
        Commit("h31", "Hotfix PROJ-31: crlf");
        Write("Lines.txt", "a\nb\nc\nd\n");
        Commit("h30", "Hotfix PROJ-30: drop the old rule");
        Write("README.md", "Shop\n====\n\nThe shop!\n");
        Commit("h32", "Hotfix PROJ-32: readme");
        Git("checkout", "-q", "dev");
        // A hook that fails every commit: a settled pick must not run it, as a clean cherry-pick doesn't.
        File.WriteAllText(Path.Combine(root, ".git", "hooks", "pre-commit"), "#!/bin/sh\nexit 1\n");
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(Path.Combine(root, ".git", "hooks", "pre-commit"), (UnixFileMode)0b111_101_101);
        var repo = Repo();

        // CRLF markers are read: one clash on line 2, either side can be taken.
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", Plan("PROJ-2", "PROJ-3", "PROJ-4", "PROJ-6"), Date: Day), Hooks());
        Assert.Equal(sha["p2"], (string)r["conflict"]!["from"]!);
        Assert.True((bool)r["conflict"]!["bySide"]!);
        Assert.Equal((2, 2, 1), Lines(Clash(r)["branch"]!));
        Assert.Equal(sha["h31"], (string)Clash(r)["last"]!["commit"]!);
        var worktree = Path.Combine(root, (string)r["worktree"]!);
        r = ReleaseBuild.Continue(repo, null, "ticket", Hooks());
        // The byte-order mark and the line endings stay: the pick changes line 2 alone.
        Assert.Equal(Crlf("two, PROJ-2"), File.ReadAllBytes(Path.Combine(worktree, "Crlf.cs")));

        // The target deleted the line the ticket changes: the summary names the deleting hotfix, not the neighbours' commit.
        Assert.Equal(sha["p3"], (string)r["conflict"]!["from"]!);
        Assert.Equal(0, (int)Clash(r)["branch"]!["count"]!);
        Assert.Equal((sha["h30"], "PROJ-30"), ((string)Clash(r)["last"]!["commit"]!, (string)Clash(r)["last"]!["tickets"]![0]!));
        r = ReleaseBuild.Continue(repo, null, "target", Hooks());

        // A hand fix whose heading has an underline of seven = is no conflict marker.
        Assert.Equal(sha["p4"], (string)r["conflict"]!["from"]!);
        File.WriteAllText(Path.Combine(worktree, "README.md"), "Shop\n=======\n\nThe shop, fixed.\n");
        r = ReleaseBuild.Continue(repo, null, null, Hooks());
        Assert.Equal("built", (string)r["state"]!);
        Assert.Equal("1\t1\tCrlf.cs", Git("show", "--numstat", "--format=", "release/uat-2026-12-05~3"));

        // A promotion holding PROJ-6 back isn't "the same as tested": the commit not copied is named.
        r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", Promote: "release/uat-2026-12-05", Branch: "release/prod-2026-12-05",
            Hold: new Dictionary<string, string> { ["PROJ-6"] = "not approved" }, Date: Day), Hooks());
        Assert.Equal("built", (string)r["state"]!);
        var (json, _) = Record((string)r["record"]!);
        Assert.False((bool)json["promotes"]!["sameAsTested"]!);
        var missing = json["promotes"]!["differences"]!.AsArray().Single()!;
        Assert.Equal(("dropped", "PROJ-6"), ((string)missing["what"]!, (string)missing["tickets"]![0]!));
        Assert.Contains("(PROJ-6) isn't here.", (string)r["check"]!, StringComparison.Ordinal);

        // Dropping from a built release needs its name.
        Assert.Contains("--branch", Assert.Throws<StangentException>(() => ReleaseBuild.Drop(repo, "PROJ-4", null, null, Hooks())).Message, StringComparison.Ordinal);
    }

    (JsonObject Json, string Md) Record(string path)
    {
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(root, path)))!.AsObject();
        return (json, File.ReadAllText(Path.Combine(root, Path.ChangeExtension(path, ".md"))));
    }

    /// <summary>The commit a -x line names: the last one, as git appends.</summary>
    static string XLine(string message) =>
        message.Split('\n').Last(l => l.StartsWith("(cherry picked from commit ", StringComparison.Ordinal))["(cherry picked from commit ".Length..^1];
}
