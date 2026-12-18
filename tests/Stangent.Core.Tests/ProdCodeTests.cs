using Stangent.Dashboard;
using Stangent.Spec.Fsd;

namespace Stangent.Core.Tests;

/// <summary>D812, D813: the code the FSD is compared with is prod's.</summary>
public sealed class ProdCodeTests : IDisposable
{
    readonly TempRepo repo = new("version: 1\n");

    public ProdCodeTests()
    {
        Git("init", "-q", "-b", "main");
        Put("src/app.ts", "export const a = 1;\n");
        Commit("app");
    }

    public void Dispose() => repo.Dispose();

    string Root => repo.Root;
    StangentRepo Repo => StangentRepo.Discover(Root);
    string Head => Stangent.Graph.Git.Head(Root);

    string Git(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        return output.Trim();
    }

    void Commit(string message)
    {
        Git("add", "-A");
        Git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", message);
    }

    void Put(string path, string text)
    {
        var full = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    [Fact]
    public void Prod_is_the_branch_release_prod_names_and_on_it_nothing_is_refused()
    {
        var prod = ProdCode.Require(Repo, "fsd review");
        Assert.Equal(("main", Head), (prod.Ref, prod.Commit));
        Assert.Equal($"prod: main at {Head[..7]}", prod.Shown);
        Assert.Null(ProdCode.Against(Repo));   // prod is checked out: the working files, as before
    }

    [Fact]
    public void A_branch_that_changes_only_stangents_own_files_passes_and_names_prods_commit()
    {
        var main = Head;
        Git("switch", "-q", "-c", "dev");
        Put("specs/fsd/shop/rulings.yaml", "rulings\n");
        Put(".stangent/run.json", "{}\n");
        File.AppendAllText(Path.Combine(Root, "stangent.yaml"), "# a note\n");
        Commit("rulings");
        Assert.Equal(main, ProdCode.Require(Repo, "fsd review").Commit);
        Assert.Equal(main, ProdCode.Against(Repo));
    }

    [Fact]
    public void Committed_code_that_differs_from_prod_is_refused_and_uncommitted_is_left_to_the_finding_checks()
    {
        Git("switch", "-q", "-c", "dev");
        Put("src/app.ts", "export const a = 2;\n");
        Put("src/new.ts", "export const b = 1;\n");
        ProdCode.Require(Repo, "fsd review");   // uncommitted and untracked: a finding citing them fails its own check
        Commit("dev code");
        var e = Assert.Throws<StangentException>(() => ProdCode.Require(Repo, "fsd review"));
        Assert.Equal(("not_prod", ExitCodes.Failed), (e.Code, e.ExitCode));
        Assert.Contains("`fsd review`", e.Message);
        Assert.Contains("2 committed files", e.Message);
        Assert.Contains("git switch --detach main", e.Message);
        Assert.Equal(["  src/app.ts", "  src/new.ts"], e.Details);
    }

    [Fact]
    public void The_remote_branch_comes_before_the_local_one()
    {
        var pushed = Head;
        Git("update-ref", "refs/remotes/origin/main", pushed);
        Put("src/app.ts", "export const a = 3;\n");
        Commit("not pushed");
        var prod = ProdCode.Find(Repo);
        Assert.Equal(("origin/main", pushed), (prod.Ref, prod.Commit));
        Assert.Equal("not_prod", Assert.Throws<StangentException>(() => ProdCode.Require(Repo, "fsd sentence")).Code);
        Assert.Equal(pushed, ProdCode.Against(Repo));
    }

    [Fact]
    public void With_no_prod_branch_the_checked_out_code_is_used_and_said()
    {
        Git("branch", "-M", "develop");
        Put("src/app.ts", "export const a = 4;\n");
        var prod = ProdCode.Require(Repo, "fsd review");
        Assert.Equal(((string?)null, Head), (prod.Ref, prod.Commit));
        Assert.Contains("no prod branch 'main'", prod.Shown);
        Assert.Null(ProdCode.Against(Repo));
    }

    [Fact]
    public void A_project_can_name_another_prod_branch()
    {
        File.WriteAllText(Path.Combine(Root, "stangent.yaml"), "version: 1\nrelease: { prod: live }\n");
        Assert.Null(ProdCode.Find(Repo).Ref);
        Git("branch", "live");
        Assert.Equal("live", ProdCode.Find(Repo).Ref);
    }

    [Fact]
    public void The_dashboard_asks_whether_prods_code_changed_since_the_review()
    {
        var reviewed = Head;
        Git("switch", "-q", "-c", "dev");
        Put("src/app.ts", "export const a = 5;\n");
        Commit("dev only");
        Assert.True(DashboardServer.CodeChangedSince(Root, reviewed));            // against HEAD: dev's change counts
        Assert.False(DashboardServer.CodeChangedSince(Root, reviewed, reviewed)); // against prod: unchanged
    }
}
