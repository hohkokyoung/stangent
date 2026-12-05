using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Graph;
using Stangent.Tickets.Release;

namespace Stangent.Core.Tests;

/// <summary>
/// Phase 7b bar 1 (D630): `release plan` on a scripted <c>main</c>/<c>uat</c>/<c>dev</c> repo with a squashed ticket, a merged MR
/// of three commits, a ticket over two MRs, a key only in a branch name, a commit naming two tickets, a commit naming none, a
/// commit already on <c>uat</c> under another id, and two planted findings: a left-out ticket's method a released one calls,
/// and a migration out of order. The code map is a real graph build of the scratch repo's <c>dev</c>.
/// </summary>
public sealed class ReleasePlanTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-release-").FullName;
    readonly Dictionary<string, string> sha = [];

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    string Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "-c", "user.name=Dev", "-c", "user.email=dev@example.invalid", "-c", "commit.gpgsign=false" }.Concat(args)) psi.ArgumentList.Add(a);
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

    void Merge(string branch, string message)
    {
        Git("checkout", "-q", "dev");
        Git("merge", "-q", "--no-ff", branch, "-m", message);
    }

    const string Mailer = """
        namespace App;

        public class Mailer
        {
            public void Send(string to)
            {
            }
        }
        """;

    const string MailerWithWelcome = """
        namespace App;

        public class Mailer
        {
            public void Send(string to)
            {
            }

            public void SendWelcome(string to)
            {
                Send(to);
            }
        }
        """;

    const string Orders = """
        namespace App;

        public class Orders
        {
            public decimal Total()
            {
                return 100m;
            }
        }
        """;

    const string OrdersWithDiscount = """
        namespace App;

        public class Orders
        {
            public decimal Total()
            {
                return 100m;
            }

            public decimal Discount(decimal pct)
            {
                return Rounding.Round(Total() * pct);
            }
        }
        """;

    const string Rounding = """
        using System;

        namespace App;

        public static class Rounding
        {
            public static decimal Round(decimal value)
            {
                return Math.Round(value, 2);
            }
        }
        """;

    /// <summary>The scripted history: base on main; uat from main with PROJ-13's first commit cherry-picked and a hotfix; dev.</summary>
    void Script()
    {
        Git("init", "-q", "-b", "main");
        File.Copy(Path.Combine(RepoRoot.Find(), "global.json"), Path.Combine(root, "global.json"));
        Write(".gitignore", "bin/\nobj/\n.stangent/\n");
        Write("stangent.yaml", "version: 1\n");
        Write("README.md", "# Shop\n\nTeh shop.\n");
        Write("App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n</Project>\n");
        Write("App/Orders.cs", Orders);
        Write("App/Rounding.cs", Rounding);
        Write("App/Mailer.cs", Mailer);
        Write("App/Migrations/001_Init.cs", "namespace App.Migrations;\n\npublic class Migration001\n{\n}\n");
        Commit("base", "Initial shop");
        // PROJ-17's first part reached uat by history; its second part is only on dev.
        Write("App/Notes.cs", "namespace App;\n\npublic class Notes\n{\n    public string[] All() => [];\n}\n");
        Commit("p17a", "PROJ-17 notes model");
        Git("branch", "uat");
        Git("checkout", "-q", "-b", "dev");

        // A squashed ticket: one commit. Its Discount calls Rounding.Round, which left-out PROJ-21 changes next ("changed").
        Write("App/Orders.cs", OrdersWithDiscount);
        Commit("p12", "PROJ-12: add a discount to orders (#5)");
        Write("App/Rounding.cs", Rounding.Replace("Math.Round(value, 2)", "Math.Round(value, 2, MidpointRounding.AwayFromZero)", StringComparison.Ordinal));
        Commit("p21", "PROJ-21: round halves away from zero");

        Write("App/Notes.cs", "namespace App;\n\npublic class Notes\n{\n    public string[] All() => [];\n\n    public string[] Find(string word) => [];\n}\n");
        Commit("p17b", "PROJ-17 notes search");

        // A merged MR of three commits, none naming its ticket: the branch does.
        Git("checkout", "-q", "-b", "feature/PROJ-13-invoices");
        Write("App/Invoice.cs", "namespace App;\n\npublic class Invoice\n{\n    public decimal Amount { get; set; }\n}\n");
        Commit("p13a", "invoice model");
        Write("App/Invoices.cs", "using System.Linq;\n\nnamespace App;\n\npublic class Invoices\n{\n    public decimal Sum(Invoice[] all)\n    {\n        return all.Sum(i => i.Amount);\n    }\n}\n");
        Commit("p13b", "invoice totals");
        Write("App/InvoiceChecks.cs", "namespace App;\n\npublic static class InvoiceChecks\n{\n    public static bool Positive(Invoice i) => i.Amount > 0;\n}\n");
        Commit("p13c", "invoice checks");
        Merge("feature/PROJ-13-invoices", "Merge branch 'feature/PROJ-13-invoices' into dev");
        Git("branch", "feature/PROJ-14-email");

        // Left out: PROJ-15 adds Mailer.SendWelcome, which PROJ-14's second MR calls ("added").
        Write("App/Mailer.cs", MailerWithWelcome);
        Commit("p15", "PROJ-15: add SendWelcome to the mailer (#6)");

        // A ticket over two MRs, merged as GitHub merges them; its commits name nothing.
        Git("checkout", "-q", "-b", "feature/PROJ-14-page");
        Write("App/Welcome.cs", "namespace App;\n\npublic class Welcome\n{\n    public string Title() => \"Welcome\";\n}\n");
        Commit("p14a", "welcome page");
        Merge("feature/PROJ-14-page", "Merge pull request #7 from acme/feature/PROJ-14-page\n\nPROJ-14 welcome page");
        // A commit naming nothing, then dev merged back into the second MR's branch, GitLab's way: its body names PROJ-14,
        // but what it brings is dev's own work, never PROJ-14's.
        Write("App/Tidy.cs", "namespace App;\n\npublic static class Tidy\n{\n}\n");
        Commit("tidy", "Tidy the folder");
        Git("checkout", "-q", "feature/PROJ-14-email");
        Git("merge", "-q", "--no-ff", "dev", "-m", "Merge branch 'dev' into 'feature/PROJ-14-email'\n\nSync PROJ-14 with dev\n\nSee merge request acme/shop!8");
        Write("App/Signup.cs", "namespace App;\n\npublic class Signup\n{\n    public void Done(Mailer mailer, string to)\n    {\n        mailer.SendWelcome(to);\n    }\n}\n");
        Commit("p14b", "send the welcome email");
        Merge("feature/PROJ-14-email", "Merge pull request #8 from acme/feature/PROJ-14-email\n\nPROJ-14 welcome email");

        // Left out: a migration numbered before the released one below.
        Write("App/Migrations/002_AddTags.cs", "namespace App.Migrations;\n\npublic class Migration002\n{\n}\n");
        Commit("p19", "PROJ-19: tags table");

        // A key only in a branch name; its commit names nothing, and brings migration 003.
        Git("checkout", "-q", "-b", "feature/proj-16-tags");
        Write("App/Tags.cs", "namespace App;\n\npublic class Tags\n{\n    public string[] All() => [];\n}\n");
        Write("App/Migrations/003_TagIndex.cs", "namespace App.Migrations;\n\npublic class Migration003\n{\n}\n");
        Commit("p16", "add tags");
        // Merged with a change of its own in the merge commit, as a conflict fix leaves.
        Git("checkout", "-q", "dev");
        Git("merge", "-q", "--no-ff", "--no-commit", "feature/proj-16-tags");
        Write("README.md", "# Shop\n\nTeh shop!\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Merge branch 'feature/proj-16-tags' into dev");
        sha["m16"] = Git("rev-parse", "HEAD");

        // A commit naming two tickets, PROJ-20 not in the release; and one naming none.
        Write("App/Orders.cs", OrdersWithDiscount.Replace("return 100m;", "return Rounding.Round(100m);", StringComparison.Ordinal));
        Commit("p12p20", "PROJ-12 PROJ-20: round the total too");
        Write("README.md", "# Shop\n\nThe shop.\n");
        Commit("typo", "Fix a typo in the readme");

        // uat: PROJ-13's first commit cherry-picked last week (another id, same change), then a hotfix dev lacks.
        Git("checkout", "-q", "uat");
        Git("cherry-pick", "-x", sha["p13a"]);
        sha["p13a-uat"] = Git("rev-parse", "HEAD");
        Write("App/Mailer.cs", Mailer.Replace("    public void Send(string to)\n    {\n    }", "    public void Send(string to)\n    {\n        if (to.Length == 0) return;\n    }", StringComparison.Ordinal));
        Commit("hotfix", "Hotfix: skip an empty address");
        Git("checkout", "-q", "dev");
    }

    async Task<JsonObject> Plan(string target, params string[] keys)
    {
        var repo = StangentRepo.Discover(root);
        var (graph, _) = await GraphBuilder.BuildAsync(repo, new BuildOptions(), TestContext.Current.CancellationToken);
        Assert.Empty(graph.LoadErrors);
        return ReleasePlan.Run(repo, graph, new ReleasePlan.Options(keys, "dev", target, k => new ReleasePlan.Title($"title of {k}", null)));
    }

    static JsonObject Ticket(JsonObject plan, string key) => plan["tickets"]!.AsArray().Single(t => (string)t!["key"]! == key)!.AsObject();

    static List<string> Shas(JsonNode? list) => [.. list!.AsArray().Select(c => (string)c!["commit"]!)];

    [Fact]
    public async Task Bar_1_picks_each_tickets_commits_skips_the_one_on_uat_lists_the_doubtful_and_flags_both_plants()
    {
        Script();
        var before = Git("status", "--porcelain");
        var plan = await Plan("uat", "PROJ-12", "PROJ-13", "PROJ-14", "PROJ-16", "PROJ-17", "PROJ-99");

        // Exactly the right commits for every ticket: none wrong, none missed, merges never.
        Assert.Equal([sha["p12"], sha["p12p20"]], Shas(Ticket(plan, "PROJ-12")["commits"]));
        Assert.Equal([sha["p13b"], sha["p13c"]], Shas(Ticket(plan, "PROJ-13")["commits"]));
        Assert.Equal([sha["p14a"], sha["p14b"]], Shas(Ticket(plan, "PROJ-14")["commits"]));
        Assert.Equal([sha["p16"]], Shas(Ticket(plan, "PROJ-16")["commits"]));
        Assert.Equal([sha["p17b"]], Shas(Ticket(plan, "PROJ-17")["commits"]));
        // Found only through their merges: the merged branch's name, and GitHub's PR body.
        Assert.Contains("branch feature/proj-16-tags", (string)Ticket(plan, "PROJ-16")["commits"]![0]!["foundBy"]![0]!["via"]!, StringComparison.Ordinal);
        Assert.Contains("branch feature/PROJ-13-invoices", (string)Ticket(plan, "PROJ-13")["commits"]![1]!["foundBy"]![0]!["via"]!, StringComparison.Ordinal);
        Assert.Contains("branch acme/feature/PROJ-14-email", (string)Ticket(plan, "PROJ-14")["commits"]![1]!["foundBy"]![0]!["via"]!, StringComparison.Ordinal);
        var picked = Shas(plan["picked"]);
        Assert.Equal(new[] { "p12", "p12p20", "p13b", "p13c", "p14a", "p14b", "p16", "p17b" }.Select(n => sha[n]).Order(), picked.Order());
        // In dev's order: each commit after the ones it was built on.
        Assert.True(picked.IndexOf(sha["p13b"]) < picked.IndexOf(sha["p13c"]) && picked.IndexOf(sha["p12"]) < picked.IndexOf(sha["p12p20"]));
        Assert.Equal("title of PROJ-12", (string)Ticket(plan, "PROJ-12")["title"]!);

        // The one already on uat under another id: skipped, and named with its uat id.
        var skipped = plan["skipped"]!.AsArray().Single()!;
        Assert.Equal(sha["p13a"], (string)skipped["commit"]!);
        Assert.Equal(sha["p13a-uat"], (string)skipped["onTargetAs"]!);

        // The doubtful three, listed: a commit naming two tickets, a commit naming none, a ticket partly on uat; and a key nowhere.
        var unplaced = plan["unplaced"]!;
        Assert.Equal(sha["p12p20"], (string)unplaced["otherTickets"]!.AsArray().Single()!["commit"]!);
        Assert.Equal("PROJ-20", (string)unplaced["otherTickets"]![0]!["others"]![0]!);
        Assert.Equal(new[] { sha["tidy"], sha["typo"] }.Order(), Shas(unplaced["noTicket"]).Order());
        // Partly on uat: PROJ-13 by a cherry-pick (patch id), PROJ-17 by history.
        Assert.Equal(["PROJ-13", "PROJ-17"], unplaced["partShipped"]!.AsArray().Select(p => (string)p!["key"]!));
        Assert.Equal(sha["p17a"], (string)Ticket(plan, "PROJ-17")["onTargetIn"]!["commit"]!);
        Assert.Equal([sha["m16"]], Shas(unplaced["mergesWithOwnChanges"]));
        Assert.Equal("PROJ-99", (string)unplaced["keysNotFound"]!.AsArray().Single()!);
        Assert.Equal("notFound", (string)Ticket(plan, "PROJ-99")["status"]!);
        Assert.Equal(sha["p12p20"], (string)plan["shared"]!.AsArray().Single()!["commit"]!);
        Assert.Equal(["PROJ-15", "PROJ-19", "PROJ-21"], plan["leftOut"]!.AsArray().Select(g => (string)g!["key"]!));

        // Planted: PROJ-14 calls Mailer.SendWelcome, which only left-out PROJ-15 added (won't build); PROJ-12 calls
        // Rounding.Round, which left-out PROJ-21 changed (runs on uat's older version). Nothing else.
        var findings = plan["dependencies"]!["findings"]!.AsArray();
        Assert.Equal(2, findings.Count);
        var added = findings.Single(f => (string)f!["kind"]! == "added")!;
        Assert.Equal(("PROJ-14", "PROJ-15", "✅"), ((string)added["ticket"]!, (string)added["needs"]!, (string)added["mark"]!));
        Assert.EndsWith("SendWelcome", (string)added["to"]!["name"]!, StringComparison.Ordinal);
        Assert.Equal(["add", "hold", "without"], added["choices"]!.AsArray().Select(c => (string)c!["choice"]!));
        var changed = findings.Single(f => (string)f!["kind"]! == "changed")!;
        Assert.Equal(("PROJ-12", "PROJ-21"), ((string)changed["ticket"]!, (string)changed["needs"]!));
        Assert.EndsWith("Round", (string)changed["to"]!["name"]!, StringComparison.Ordinal);
        Assert.Equal(4, plan["dependencies"]!["blindSpots"]!.AsArray().Count);

        // Planted: migration 003 goes with PROJ-16 while 002 (PROJ-19) is left out.
        var migrations = plan["migrations"]!;
        Assert.Equal(["2", "3"], migrations["missing"]!.AsArray().Select(m => (string)m!["number"]!));
        var late = migrations["outOfOrder"]!.AsArray().Single()!;
        Assert.Equal(("3", "PROJ-16", "2", "PROJ-19"), ((string)late["number"]!, (string)late["tickets"]![0]!, (string)late["after"]![0]!["number"]!, (string)late["after"]![0]!["needs"]!));

        // D621: the hotfix on uat, not the cherry-picked copy.
        Assert.Equal([sha["hotfix"]], Shas(plan["targetOnly"]));

        // In plain words, and nothing in the repo changed.
        var md = ReleasePlan.Markdown(plan);
        Assert.Contains("**PROJ-99** is named by no commit", md, StringComparison.Ordinal);
        Assert.Contains("it also names PROJ-20", md, StringComparison.Ordinal);
        Assert.Contains("**PROJ-13** is partly on `uat` already", md, StringComparison.Ordinal);
        Assert.Contains("holds changes of its own", md, StringComparison.Ordinal);
        Assert.Contains("✅ **PROJ-14 needs PROJ-15** (added)", md, StringComparison.Ordinal);
        Assert.Contains("⚠ **Out of order:**", md, StringComparison.Ordinal);
        Assert.Contains("Hotfix: skip an empty address", md, StringComparison.Ordinal);
        Assert.Equal(before, Git("status", "--porcelain"));
        Assert.Equal("dev", Git("rev-parse", "--abbrev-ref", "HEAD"));
    }

    [Fact]
    public async Task To_a_target_with_none_of_it_every_commit_goes_and_nothing_is_skipped()
    {
        Script();
        var plan = await Plan("main", "PROJ-13");
        Assert.Equal([sha["p13a"], sha["p13b"], sha["p13c"]], Shas(Ticket(plan, "PROJ-13")["commits"]));
        Assert.Equal("ready", (string)Ticket(plan, "PROJ-13")["status"]!);
        Assert.Empty(plan["skipped"]!.AsArray());
        Assert.Empty(plan["targetOnly"]!.AsArray());
    }

    [Theory]
    [InlineData("src/NzbDrone.Core/Datastore/Migration/205_add_tags.cs", "205")]
    [InlineData("Data/Migrations/20240101120000_Init.cs", "20240101120000")]
    [InlineData("db/migrate/V12__users.sql", "12")]
    [InlineData("src/Migrations/README.md", null)]
    [InlineData("src/Orders/205_thing.cs", null)]
    public void A_migration_is_a_numbered_file_in_a_migrations_folder(string path, string? number) =>
        Assert.Equal(number, ReleasePlan.MigrationNumber(path)?.ToString());

    [Fact]
    public void Keys_come_from_the_release_projects_only_and_never_from_the_branch_merged_into()
    {
        var keys = new ReleaseKeys(["PROJ"]);
        Assert.Equal(["PROJ-12", "PROJ-20"], keys.In("PROJ-12 proj-20: UTF-8 and SHA-256, not OTHER-1"));
        Assert.Empty(keys.InMerge("Merge branch 'dev' into feature/PROJ-12-login").Keys);
        Assert.Equal(["PROJ-12"], keys.InMerge("Merge pull request #5 from acme/feature/PROJ-12-login").Keys);
        Assert.Equal(["PROJ-7"], keys.InMerge("Merge branch 'fix' into 'dev'\n\nPROJ-7 Fix the login\n\nSee merge request acme/shop!5").Keys);
    }
}
