using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Graph;
using Stangent.Graph.Impact;
using Stangent.Spec.Pages;
using Stangent.Tickets;
using Stangent.Tickets.Fix;
using Stangent.Tickets.Proof;
using Stangent.Tickets.Secrets;

namespace Stangent.Core.Tests;

/// <summary>
/// Phase 4's minimal fix loop (D343–D350) on <c>tests/fixtures/fix-shop</c>, a small .NET repo whose bug has a failing
/// test, in a real git repo with a real worktree. A fake runner stands in for <c>dotnet build</c> and <c>dotnet test</c>
/// with canned reports, the fixer's edits and plan are made by the test, and the rebuilt graph is canned: no LLM, no
/// test framework run, nothing paid.
/// </summary>
public class FixLoopTests
{
    const string Key = "SHOP-1";
    const string TestFile = "Shop.Tests/OrderLimitTests.cs";
    const string TestName = "Shop.Tests.OrderLimitTests.Orders_over_100_wait_for_approval";
    const string Place = "Shop.Core|M:Shop.Core.OrderService.Place(System.Decimal)";
    const string Service = "Shop.Core/OrderService.cs";
    const string Expected = "Orders over 100 wait for approval until someone approves them.";
    const string Description = """
        ### Current Behavior

        An order of 150 is placed without approval.

        ### Expected Behavior

        Orders over 100 wait for approval until someone approves them.

        ### Steps To Reproduce

        Call `OrderService.Place` with 150.
        """;

    static string Fixture => Path.Combine(RepoRoot.Find(), "tests", "fixtures", "fix-shop");

    /// <summary>The fixture in its own git repo, the ticket pulled and bundled, and its bug proof reproduced.</summary>
    sealed class Rig : IDisposable
    {
        public TempRepo Temp { get; }
        public string Root => Temp.Root;
        public StangentRepo Repo { get; private set; }
        public Runner Runner { get; } = new();
        public string Base { get; }
        public FixPaths Paths => new(Root, Key);
        public string Wt => Paths.Worktree;

        public Rig(string extra = "", bool trackConfig = true, bool reproduce = true)
        {
            Temp = new TempRepo($"version: 1\ntickets:\n  site: acme.atlassian.net\n  replay: replay\n  aiPoints: false\n{extra}");
            Repo = Temp.Repo;
            foreach (var file in Directory.EnumerateFiles(Fixture, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(Fixture, file);
                if (rel.StartsWith("proof", StringComparison.Ordinal) || rel.Contains("/bin/") || rel.Contains("/obj/")) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Root, rel))!);
                File.Copy(file, Path.Combine(Root, rel));
            }
            TicketFixtures.Make(Path.Combine(Root, "replay"), Key, "Bug", "Big orders skip approval", Description);
            Git("init", "-q");
            // Untracked and not ignored, as a repo that doesn't commit stangent.yaml has it (D353).
            if (trackConfig) Git("add", "-A");
            else Git("add", "-A", "--", ".", ":!stangent.yaml");
            Git("commit", "-q", "-m", "the shop");
            Base = Git("rev-parse", "HEAD").Trim();
            GraphStore.Save(Graph(Base, withProofTest: false), GraphStore.PathFor(Repo));

            var tracker = Trackers.Open(Repo, new MemorySecretStore(), TextWriter.Null, null);
            TicketPull.RunAsync(Repo, tracker, Key).GetAwaiter().GetResult();
            var ctx = TicketContext.Load(Repo);
            TicketPoints.Update(Repo, ctx, Key, [], [], "Pat Developer");
            TicketBundle.Build(Repo, ctx, Key);
            if (reproduce) Reproduce();
        }

        /// <summary>As <c>ticket prove</c> leaves it: the test in the checkout, uncommitted, and a reproduced proof.</summary>
        void Reproduce()
        {
            var step = BugProof.Prepare(Repo, TicketContext.Load(Repo), Key, null);
            Assert.Equal(StepSpec.BugReproducer, step.Agent);
            File.Copy(Path.Combine(Fixture, "proof", "OrderLimitTests.cs"), Path.Combine(Root, TestFile));
            Runner.Tests.Enqueue(Failure());
            Runner.All = TestReportTests.Trx((TestName, "Failed", "Assert.True() Failure\nExpected: True\nActual:   False", ""));
            File.WriteAllText(Path.Combine(Root, ".stangent", "tickets", Key, "prove", "output.json"), new JsonObject
            {
                ["outcome"] = "test-written", ["target"] = "dotnet:Shop.Tests/Shop.Tests.csproj", ["testFile"] = TestFile, ["testName"] = TestName,
                ["assertion"] = new JsonObject { ["line"] = 12, ["text"] = "Assert.True(order.NeedsApproval, \"an order of 150 was placed without approval\");" },
                ["expectedQuote"] = Expected, ["actualQuote"] = "An order of 150 is placed without approval.", ["shows"] = "Expected: True",
            }.ToJsonString());
            var claude = JsonNode.Parse("""{"type":"result","subtype":"success","num_turns":5,"rounds":5,"total_cost_usd":0.4}""");
            BugProof.CheckAsync(Repo, Key, claude, Runner).GetAwaiter().GetResult();
            Assert.Equal("reproduced", (string?)BugProof.Load(new TicketPaths(Root, Key))!["outcome"]);
            Runner.Commands.Clear();
            Runner.Cwds.Clear();
        }

        public static string Failure() => TestReportTests.Trx((TestName, "Failed", "Assert.True() Failure\nExpected: True\nActual:   False",
            $"   at Shop.Tests.OrderLimitTests.Orders_over_100_wait_for_approval() in /ci/{TestFile}:line 12"));

        public static string Pass() => TestReportTests.Trx((TestName, "Passed", null, null));

        public string Git(params string[] args)
        {
            var psi = new ProcessStartInfo("git") { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            psi.Environment["GIT_AUTHOR_NAME"] = psi.Environment["GIT_COMMITTER_NAME"] = "Test";
            psi.Environment["GIT_AUTHOR_EMAIL"] = psi.Environment["GIT_COMMITTER_EMAIL"] = "test@example.invalid";
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEnd();
            var error = p.StandardError.ReadToEnd();
            p.WaitForExit();
            Assert.True(p.ExitCode == 0, $"git {string.Join(' ', args)}: {error}");
            return output;
        }

        public string WtGit(params string[] args) => Git(["-C", Wt, .. args]);

        public string WtGitIn(string worktree, params string[] args) => Git(["-C", worktree, .. args]);

        public JsonObject Start(string? baseRef = null, bool replace = false) => FixLoop.Start(Repo, Key, baseRef, replace);

        public JsonObject Prepare(string context = "files") => FixLoop.Prepare(Repo, Key, context);

        /// <summary>The fixer's edit: the comparison uses the limit itself.</summary>
        public void Fix() => Edit(Service, s => s.Replace("total > ApprovalLimit * 10", "total > ApprovalLimit"));

        public void Edit(string rel, Func<string, string> change)
        {
            var path = Path.Combine(Wt, rel);
            File.WriteAllText(path, change(File.Exists(path) ? File.ReadAllText(path) : ""));
        }

        public static JsonObject Plan(string file = Service, string? point = "OrderService.Place", JsonObject? why = null) => new()
        {
            ["changes"] = new JsonArray(Change(file, point, why)),
        };

        public static JsonObject Change(string file = Service, string? point = "OrderService.Place", JsonObject? why = null)
        {
            var c = new JsonObject { ["file"] = file, ["why"] = why ?? new JsonObject { ["kind"] = "ticket", ["quote"] = Expected } };
            if (point is not null) c["point"] = point;
            return c;
        }

        public static JsonNode Claude(string subtype = "success", int rounds = 12, double usd = 0.5) => new JsonObject
        {
            ["type"] = "result", ["subtype"] = subtype, ["num_turns"] = rounds, ["rounds"] = rounds, ["total_cost_usd"] = usd,
            ["stangent_run"] = new JsonObject { ["agent"] = "stangent-fixer", ["model"] = "claude-sonnet-5-5", ["effort"] = "medium", ["mode"] = "agentic", ["claudeVersion"] = "9.9.9" },
        };

        public Func<StangentRepo, CancellationToken, Task<CodeGraph?>> Rebuilt { get; set; } = (_, _) => Task.FromResult<CodeGraph?>(Graph("next", withProofTest: true));

        /// <summary>The fixer's call ended: its plan written where the driver writes it, then code's checks. A passing
        /// test run is queued unless the test says otherwise.</summary>
        public JsonObject Check(JsonObject? plan, JsonNode? claude = null, bool queuePass = true)
        {
            Directory.CreateDirectory(Paths.Work);
            if (plan is null) { if (File.Exists(Paths.Output)) File.Delete(Paths.Output); }
            else File.WriteAllText(Paths.Output, plan.ToJsonString());
            if (queuePass && Runner.Tests.Count == 0) { Runner.Tests.Enqueue(Pass()); Runner.All = TestReportTests.Trx((TestName, "Passed", null, null), ("Shop.Tests.ReceiptTests.A_paid_order_says_paid", "Passed", null, null)); }
            return FixLoop.CheckAsync(Repo, Key, claude ?? Claude(), Runner, (r, ct) => Rebuilt(r, ct), TestContext.Current.CancellationToken).GetAwaiter().GetResult();
        }

        public JsonObject State => FixLoop.Load(Paths)!;

        public void Dispose()
        {
            if (Directory.Exists(Wt)) { try { Git("worktree", "remove", "--force", Wt); } catch (Xunit.Sdk.XunitException) { } }
            Temp.Dispose();
        }
    }

    /// <summary>The fixture's code as the graph sees it; with the proof's test once it's on the branch.</summary>
    static CodeGraph Graph(string commit, bool withProofTest)
    {
        var g = new CodeGraph { Commit = commit };
        var f = new ProjectFragment { ProjectId = "project:all", Fingerprint = "x" };
        const string core = "project:Shop.Core/Shop.Core.csproj", tests = "project:Shop.Tests/Shop.Tests.csproj";
        const string receipt = "Shop.Core|M:Shop.Core.Receipts.For(Shop.Core.Order)", receiptTest = "Shop.Tests|M:Shop.Tests.ReceiptTests.A_paid_order_says_paid";
        f.Nodes.AddRange([
            new Node(core, NodeKind.Project, "Shop.Core"), new Node(tests, NodeKind.Project, "Shop.Tests"),
            new Node("Shop.Core|T:Shop.Core.OrderService", NodeKind.Type, "OrderService", core, Service, 7, 16),
            new Node(Place, NodeKind.Method, "OrderService.Place", core, Service, 11, 16),
            new Node(receipt, NodeKind.Method, "Receipts.For", core, Service, 20, 20),
            new Node(receiptTest, NodeKind.Method, "ReceiptTests.A_paid_order_says_paid", tests, "Shop.Tests/ReceiptTests.cs", 9, 9, IsTest: true),
        ]);
        f.Edges.Add(new Edge(receiptTest, receipt, EdgeKind.Calls, Label.Certain));
        if (withProofTest)
        {
            const string proofTest = "Shop.Tests|M:Shop.Tests.OrderLimitTests.Orders_over_100_wait_for_approval";
            f.Nodes.Add(new Node(proofTest, NodeKind.Method, "OrderLimitTests.Orders_over_100_wait_for_approval", tests, TestFile, 10, 14, IsTest: true));
            f.Edges.Add(new Edge(proofTest, Place, EdgeKind.Calls, Label.Certain));
        }
        g.Fragments[f.ProjectId] = f;
        return g;
    }

    // ---- start ----

    [Fact]
    public void Start_makes_the_branch_and_worktree_and_commits_the_proofs_test_first()
    {
        using var rig = new Rig();
        var started = rig.Start();
        Assert.Equal("stangent/fix-SHOP-1", (string?)started["branch"]);
        Assert.True(File.Exists(Path.Combine(rig.Wt, TestFile)));
        Assert.Equal("test: reproduce SHOP-1", rig.WtGit("log", "-1", "--format=%s").Trim());
        Assert.Equal(rig.Base, rig.WtGit("rev-parse", "HEAD~1").Trim());
        Assert.Equal("stangent/fix-SHOP-1", rig.WtGit("branch", "--show-current").Trim());
        // The developer's checkout is untouched: still on its branch, the test still uncommitted there.
        Assert.Equal(rig.Base, rig.Git("rev-parse", "HEAD").Trim());
        Assert.Contains("?? " + TestFile, rig.Git("status", "--porcelain", "--untracked-files=all"));
        Assert.DoesNotContain(".stangent", rig.Git("status", "--porcelain"));   // .stangent/fix/ is git-ignored (init's lines)
        // The worktree's copy of the proof builds the worktree, not the checkout.
        Assert.True(File.Exists(BugProof.File(new TicketPaths(rig.Wt, Key))));
        Assert.Equal(0.4, (double)rig.State["proofCostUsd"]!);
        Assert.Equal("in-progress", (string?)rig.State["stop"]!["reason"]);
    }

    [Fact]
    public void Start_refuses_with_no_reproduced_proof_and_the_report_says_no_failing_test()
    {
        using var rig = new Rig(reproduce: false);
        var e = Assert.Throws<StangentException>(() => rig.Start());
        Assert.Equal("no_failing_test", e.Code);
        Assert.False(Directory.Exists(rig.Wt));
        var run = FixLoop.Report(rig.Repo, Key);
        Assert.Equal("no-failing-test", (string?)run["stop"]!["reason"]);
        Assert.Contains("stopped: no failing test", File.ReadAllText(rig.Paths.Report));
    }

    [Fact]
    public void Start_refuses_a_dirty_base_and_an_existing_run_unless_replaced()
    {
        using var rig = new Rig();
        File.AppendAllText(Path.Combine(rig.Root, Service), "// a developer's edit\n");
        var dirty = Assert.Throws<StangentException>(() => rig.Start());
        Assert.Equal("dirty_base", dirty.Code);
        Assert.Contains(Service, dirty.Message);
        rig.Git("checkout", "--", Service);

        rig.Start();
        Assert.Equal("fix_exists", Assert.Throws<StangentException>(() => rig.Start()).Code);
        rig.Edit(Service, s => s + "// left from the first run\n");
        rig.Start(replace: true);
        Assert.DoesNotContain("left from the first run", File.ReadAllText(Path.Combine(rig.Wt, Service)));
        Assert.Equal("test: reproduce SHOP-1", rig.WtGit("log", "-1", "--format=%s").Trim());
    }

    [Fact]
    public void A_replaced_run_keeps_its_records_under_runs_while_its_worktree_and_branch_go()
    {
        using var rig = new Rig();
        rig.Start();
        File.WriteAllText(Path.Combine(rig.Paths.Dir, "report.md"), "the first run's report\n");
        var started = rig.Start(replace: true);

        var kept = (string?)started["earlierRun"];
        Assert.NotNull(kept);
        Assert.StartsWith(".stangent/runs/fix/SHOP-1/", kept);
        var keptDir = Path.Combine(rig.Root, kept!);
        Assert.Equal("the first run's report\n", File.ReadAllText(Path.Combine(keptDir, "report.md")));
        Assert.True(File.Exists(Path.Combine(keptDir, Path.GetFileName(rig.Paths.State))));
        Assert.False(Directory.Exists(Path.Combine(keptDir, "worktree")));
        Assert.Contains(Stangent.Core.State.StateChanges.History(rig.Root, Stangent.Core.State.StateKinds.FixRun, "SHOP-1"), m => m.Reason.Contains(kept!, StringComparison.Ordinal));

        var again = (string?)rig.Start(replace: true)["earlierRun"];
        Assert.NotEqual(kept, again);
        Assert.Equal(2, RunShelf.Kept(rig.Paths.Dir).Count);
    }

    [Fact]
    public void Start_commits_a_proof_test_under_an_ignored_folder()
    {
        using var rig = new Rig();
        File.AppendAllText(Path.Combine(rig.Root, ".git", "info", "exclude"), "OrderLimitTests.cs\n");   // as Sonarr ignores e2e/ (D354)
        rig.Start();
        Assert.Equal("test: reproduce SHOP-1", rig.WtGit("log", "-1", "--format=%s").Trim());
        Assert.Contains(TestFile, rig.WtGit("show", "--name-only", "--format=", "HEAD"));
    }

    [Fact]
    public void Start_takes_a_base_and_copies_an_untracked_stangent_yaml_that_the_fixer_may_not_edit()
    {
        using var rig = new Rig(trackConfig: false);
        File.WriteAllText(Path.Combine(rig.Root, "NOTES.md"), "later\n");
        rig.Git("add", "NOTES.md");
        rig.Git("commit", "-q", "-m", "notes");
        File.WriteAllText(Path.Combine(rig.Root, "scratch.txt"), "untracked\n");
        var started = rig.Start(baseRef: rig.Base);
        Assert.False(File.Exists(Path.Combine(rig.Wt, "NOTES.md")));
        Assert.False(File.Exists(Path.Combine(rig.Wt, "scratch.txt")));
        var warnings = started["warnings"]!.AsArray().Select(w => (string)w!).ToList();
        Assert.Contains(warnings, w => w.Contains("scratch.txt") && !w.Contains("stangent.yaml"));
        Assert.True(File.Exists(Path.Combine(rig.Wt, "stangent.yaml")));
        Assert.Equal(["stangent.yaml"], rig.State["copied"]!.AsArray().Select(c => (string)c!));
        var limits = rig.Prepare()["next"]!["limits"]!;
        Assert.Contains($"Edit({ClaudeRules.Absolute(rig.Wt)}/stangent.yaml)", limits["disallowedTools"]!.AsArray().Select(t => (string)t!));
    }

    [Fact]
    public void A_local_file_such_as_an_sdk_pin_is_no_dirt_goes_into_the_worktree_and_out_of_every_check()
    {
        using var rig = new Rig("fix:\n  localFiles: [README.md]\n");
        File.WriteAllText(Path.Combine(rig.Root, "README.md"), "pinned for this machine\n");
        rig.Start();
        Assert.Equal("pinned for this machine\n", File.ReadAllText(Path.Combine(rig.Wt, "README.md")));
        rig.Prepare();
        rig.Fix();
        Assert.Equal("fixed", (string?)rig.Check(Rig.Plan())["status"]);
        Assert.Equal([Service], rig.WtGit("diff", "--name-only", "HEAD~1", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void A_local_folder_such_as_the_apps_build_scripts_is_copied_and_kept_out_of_every_check()
    {
        using var rig = new Rig("fix:\n  localFiles: [.app/]\n");
        Directory.CreateDirectory(Path.Combine(rig.Root, ".app", "bin"));
        File.WriteAllText(Path.Combine(rig.Root, ".app", "bin", "build.sh"), "echo build\n");   // untracked, as Sonarr's .stangent-app/ (D356)
        var started = rig.Start();
        Assert.Equal("echo build\n", File.ReadAllText(Path.Combine(rig.Wt, ".app", "bin", "build.sh")));
        Assert.DoesNotContain(started["warnings"]!.AsArray().Select(w => (string)w!), w => w.Contains(".app"));
        var limits = rig.Prepare()["next"]!["limits"]!;
        Assert.Contains($"Edit({ClaudeRules.Absolute(rig.Wt)}/.app/**)", limits["disallowedTools"]!.AsArray().Select(t => (string)t!));
        rig.Fix();
        Assert.Equal("fixed", (string?)rig.Check(Rig.Plan())["status"]);
        Assert.Equal([Service], rig.WtGit("diff", "--name-only", "HEAD~1", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    // ---- prepare ----

    [Fact]
    public void Prepare_gives_the_bundle_or_only_the_ticket_and_limits_inside_the_worktree()
    {
        using var rig = new Rig();
        rig.Start();
        var step = rig.Prepare("ticket");
        Assert.Equal("run", (string?)step["next"]!["action"]);
        Assert.Equal(FixLoop.Agent, (string?)step["next"]!["agent"]);
        var input = File.ReadAllText(rig.Paths.Input);
        Assert.Contains("Orders over 100 wait for approval", input);
        Assert.Contains("public void Orders_over_100_wait_for_approval()", input);   // the test's source
        Assert.Contains("Expected: True", input);                                       // its failure
        Assert.Contains("dotnet build 'Shop.Tests/Shop.Tests.csproj'", input);
        Assert.DoesNotContain("# The ticket bundle", input);

        var limits = step["next"]!["limits"]!;
        var wt = ClaudeRules.Absolute(rig.Wt);
        var allowed = limits["allowedTools"]!.AsArray().Select(t => (string)t!).ToList();
        var denied = limits["disallowedTools"]!.AsArray().Select(t => (string)t!).ToList();
        Assert.Contains($"Edit({wt}/**)", allowed);
        Assert.Contains(allowed, a => a.StartsWith("Bash(dotnet build 'Shop.Tests/Shop.Tests.csproj'", StringComparison.Ordinal));
        Assert.DoesNotContain(allowed, a => a.Contains(ClaudeRules.Absolute(rig.Root) + "/**", StringComparison.Ordinal));   // never the checkout
        Assert.Contains($"Edit({wt}/{TestFile})", denied);
        Assert.Contains($"Read({wt}/.stangent/**)", denied);
        Assert.Contains($"Edit({wt}/.stangent/**)", denied);
        Assert.Equal(rig.Wt, (string?)limits["cwd"]);
        Assert.Equal(30, (int)limits["maxTurns"]!);
        Assert.Equal(1.0, (double)limits["maxBudgetUsd"]!);

        Assert.Equal("already_run", Assert.Throws<StangentException>(() => { rig.Check(Rig.Plan(), queuePass: false); rig.Prepare(); }).Code);
    }

    [Fact]
    public void D430_the_fixer_gets_the_repos_committed_instructions_and_skills_and_may_not_edit_them()
    {
        using var rig = new Rig();
        void Write(string rel, string text) { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(rig.Root, rel))!); File.WriteAllText(Path.Combine(rig.Root, rel), text); }
        Write("AGENTS.md", "# AGENTS.md\n\nMoney is decimal, never double.\n");
        Write(".claude/skills/orders/SKILL.md", "---\nname: orders\ndescription: >\n  Order rules: approval,\n  limits.\n---\nApprovals go through ApprovalQueue.\n");
        Write(".claude/skills/broken/SKILL.md", "no front matter\n");
        Write(".claude/skills/orders/before/SKILL.md", "---\ndescription: nested, not a skill\n---\n");
        rig.Git("add", "AGENTS.md", ".claude/skills/orders/SKILL.md", ".claude/skills/broken/SKILL.md");
        rig.Git("commit", "-q", "-m", "instructions");
        Write(".claude/skills/draft/SKILL.md", "---\ndescription: Not committed yet.\n---\n");   // not confirmed: left out
        File.Delete(Path.Combine(rig.Root, ".claude/skills/orders/before/SKILL.md"));
        // An untracked skill is no dirt for Start (as an untracked stangent.yaml isn't); the worktree holds only committed ones.
        rig.Start();
        var step = rig.Prepare("ticket");
        var input = File.ReadAllText(rig.Paths.Input);
        Assert.Contains("# The project's own instructions (D424)", input);
        Assert.Contains("Money is decimal, never double.", input);
        Assert.Contains("| orders | Order rules: approval, limits. | `.claude/skills/orders/SKILL.md` |", input);
        Assert.DoesNotContain("| broken |", input);
        Assert.DoesNotContain(".claude/skills/draft", input);
        var denied = step["next"]!["limits"]!["disallowedTools"]!.AsArray().Select(t => (string)t!).ToList();
        var wt = ClaudeRules.Absolute(rig.Wt);
        Assert.Contains($"Edit({wt}/AGENTS.md)", denied);
        Assert.Contains($"Edit({wt}/.claude/skills/orders/**)", denied);

        var found = Stangent.Tickets.Skills.ProjectInstructions.Find(rig.Root);
        Assert.Equal([".claude/skills/draft/SKILL.md"], found.Untracked);
        Assert.Equal(["no front matter (`---` lines with a `description:`)"], found.Skills.Single(s => s.Folder == "broken").Problems);
    }

    [Fact]
    public void D703_pinned_packs_go_to_the_fixer_after_the_repos_own_skills_and_stay_protected()
    {
        // D703 changed this on purpose (owner, 2026-12-13): D435 left pinned packs out of the fixer's input and named them in
        // the report; they now go in, after the repo's own skills, marked as online packs, with the rule order said.
        using var rig = new Rig();
        void Write(string rel, string text) { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(rig.Root, rel))!); File.WriteAllText(Path.Combine(rig.Root, rel), text); }
        Write(".claude/skills/orders/SKILL.md", "---\ndescription: Order rules.\n---\nApprovals go through ApprovalQueue.\n");
        Write(".claude/skills/webapi/SKILL.md", "---\ndescription: Web API endpoints.\n---\n");
        Write(".claude/skills/webapi/PINNED.md", "- hash: 0123456789abcdef\n");   // a stack pack: pinned at its top
        Write(".claude/skills/ui-design/SKILL.md", "---\ndescription: UI work.\n---\n");
        Write(".claude/skills/ui-design/after/PINNED.md", "- hash: 0123456789abcdef\n");   // the design skill: pinned in a stage
        rig.Git("add", ".claude");
        rig.Git("commit", "-q", "-m", "skills");
        rig.Start();
        var step = rig.Prepare();
        var input = File.ReadAllText(rig.Paths.Input);
        var orders = input.IndexOf("| orders | Order rules. |", StringComparison.Ordinal);
        Assert.True(orders > 0);
        Assert.True(input.IndexOf("| ui-design (online pack) | UI work. |", StringComparison.Ordinal) > orders);   // the repo's own first
        Assert.True(input.IndexOf("| webapi (online pack) | Web API endpoints. |", StringComparison.Ordinal) > orders);
        Assert.Contains("the repo's own files win (`CLAUDE.md`, `AGENTS.md`, `DESIGN.md`), then its own skills, then the online packs", input);
        var wt = ClaudeRules.Absolute(rig.Wt);
        var denied = step["next"]!["limits"]!["disallowedTools"]!.AsArray().Select(t => (string)t!).ToList();
        Assert.Contains($"Edit({wt}/.claude/skills/webapi/**)", denied);   // read, never the fixer's to edit
        Assert.Contains($"Edit({wt}/.claude/skills/ui-design/**)", denied);

        rig.Fix();
        rig.Check(Rig.Plan());
        FixLoop.Report(rig.Repo, Key);
        Assert.DoesNotContain("Left out of the fixer's input", File.ReadAllText(rig.Paths.Report));

        var check = Stangent.Tickets.Skills.SkillPacks.Check(rig.Root);
        var agents = check["skills"]!.AsArray().ToDictionary(s => (string)s!["skill"]!, s => (bool)s!["agents"]!);
        Assert.True(agents["orders"]);
        Assert.True(agents["webapi"]);
        Assert.True(agents["ui-design"]);
        var pinned = check["skills"]!.AsArray().ToDictionary(s => (string)s!["skill"]!, s => (bool)s!["pinned"]!);
        Assert.Equal((false, true, true), (pinned["orders"], pinned["webapi"], pinned["ui-design"]));
        Assert.Null(check["leftOutOfAgents"]);
    }

    [Fact]
    public void D430_a_repo_with_no_instructions_adds_no_section()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare("ticket");
        Assert.DoesNotContain("# The project's own instructions", File.ReadAllText(rig.Paths.Input));
    }

    [Fact]
    public void With_the_bundle_the_input_has_it()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare("bundle");
        Assert.Contains("# The ticket bundle", File.ReadAllText(rig.Paths.Input));
    }

    [Fact]
    public void By_default_the_input_has_the_finders_files_and_not_the_rest_of_the_bundle()
    {
        using var rig = new Rig();
        var file = Path.Combine(rig.Root, ".stangent", "tickets", Key, "bundle.json");
        var bundle = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        bundle["points"] = new JsonArray(new JsonObject { ["kind"] = StartingPoint.File, ["id"] = Service, ["why"] = "the finder thinks Place skips approval" });
        File.WriteAllText(file, bundle.ToJsonString());
        rig.Start();
        rig.Prepare("files");   // fix-run.sh's and the CLI's default (D357)
        var input = File.ReadAllText(rig.Paths.Input);
        Assert.Contains("# Where the work likely starts", input);
        Assert.Contains($"- `{Service}`", input);
        Assert.DoesNotContain("# The ticket bundle", input);
        Assert.DoesNotContain("the finder thinks Place", input);   // no reasons, only the list
    }

    [Fact]
    public void D458_by_default_the_fixer_gets_where_the_value_goes_and_with_the_ticket_alone_it_doesnt()
    {
        var path = new ValuePath(ValuePathTests.S3Graph());
        var valuePath = ValuePath.ToJson(path.Walk([path.Find(ValuePathTests.Host)!]), [], []);
        foreach (var (context, expected) in new[] { ("files", true), ("ticket", false), ("bundle", true) })
        {
            using var rig = new Rig();
            var file = Path.Combine(rig.Root, ".stangent", "tickets", Key, "bundle.json");
            var bundle = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            bundle["valuePath"] = valuePath.DeepClone();
            File.WriteAllText(file, bundle.ToJsonString());
            rig.Start();
            rig.Prepare(context);
            var input = File.ReadAllText(rig.Paths.Input);
            Assert.Equal(expected, input.Contains("Where the value goes (D458)", StringComparison.Ordinal));
            Assert.Equal(expected, input.Contains("`HttpUri.ctor`", StringComparison.Ordinal));
            if (context == "files") Assert.Contains("\n# Where the value goes (D458)", input);   // a top-level part of the input
            Assert.Contains("**Follow the value (D458).** When your input has \"Where the value goes\"", input);
        }
    }

    [Fact]
    public void A_call_never_gets_more_than_whats_left_of_the_tickets_cap()
    {
        using var rig = new Rig("fix:\n  ticketUsd: 1.2\n");
        rig.Start();
        Assert.Equal(0.8, (double)rig.Prepare()["next"]!["limits"]!["maxBudgetUsd"]!);   // $1.20 less the proof's $0.40

        using var spent = new Rig("fix:\n  ticketUsd: 0.4\n");
        spent.Start();
        var step = spent.Prepare();
        Assert.Equal("none", (string?)step["next"]!["action"]);
        Assert.Equal("cap-hit", (string?)step["stop"]!["reason"]);
    }

    // ---- check ----

    // AU.8 (D699): a fix commit names the run that made it and the ticket version the fix started from, as git trailers.
    [Fact]
    public void A_fix_commit_names_its_run_and_the_ticket_version_it_started_from()
    {
        using var rig = new Rig();
        rig.Start();
        var state = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(rig.Paths.State))!.AsObject();
        state["ticketVersion"] = "a1f3a1f3a1f3a1f3";
        File.WriteAllText(rig.Paths.State, state.ToJsonString());
        rig.Prepare();
        rig.Fix();
        Environment.SetEnvironmentVariable("STANGENT_RUN_ID", "20261212T101010Z-abcd");
        try { Assert.Equal("fixed", (string?)rig.Check(Rig.Plan())["status"]); }
        finally { Environment.SetEnvironmentVariable("STANGENT_RUN_ID", null); }

        string Trailer(string key) => rig.WtGit("log", "-1", $"--format=%(trailers:key={key},valueonly)").Trim();
        Assert.Equal("SHOP-1", Trailer(FixLoop.Trailer));
        Assert.Equal("20261212T101010Z-abcd", Trailer(FixLoop.RunTrailer));
        Assert.Equal("a1f3a1f3a1f3a1f3", Trailer(FixLoop.VersionTrailer));
    }

    [Fact]
    public void A_fix_is_committed_when_the_repo_git_ignores_stangent_yaml()
    {
        using var rig = new Rig(trackConfig: false);
        File.AppendAllText(Path.Combine(rig.Root, ".git", "info", "exclude"), "/stangent.yaml\n");   // D355
        rig.Start();
        rig.Prepare();
        rig.Fix();
        Assert.Equal("fixed", (string?)rig.Check(Rig.Plan())["status"]);
        Assert.Equal("fix: SHOP-1", rig.WtGit("log", "-1", "--format=%s").Trim());
        Assert.Equal([Service], rig.WtGit("diff", "--name-only", "HEAD~1", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void A_fixed_report_names_the_same_code_left_unchanged_elsewhere()
    {
        using var rig = new Rig();
        File.WriteAllText(Path.Combine(rig.Root, "Shop.Core", "BulkOrders.cs"),
            "namespace Shop.Core;\n\npublic class BulkOrders\n{\n    const decimal ApprovalLimit = 100;\n    public Order Place(decimal total)\n    {\n        return new Order(total, total > ApprovalLimit * 10);\n    }\n}\n");
        rig.Git("add", "Shop.Core/BulkOrders.cs");
        rig.Git("commit", "-q", "-m", "a twin with the same flaw");
        rig.Start();
        rig.Prepare();
        rig.Fix();
        Assert.Equal("fixed", (string?)rig.Check(Rig.Plan())["status"]);
        var run = FixLoop.Report(rig.Repo, Key);
        var same = Assert.Single(run["sameCodeElsewhere"]!.AsArray());   // D360: the twin, not the fixed line or the test
        Assert.Equal("return new Order(total, total > ApprovalLimit * 10);", (string?)same!["line"]);
        Assert.Equal(["Shop.Core/BulkOrders.cs:8"], same["places"]!.AsArray().Select(p => (string)p!));
        Assert.Equal("files", (string?)run["context"]);
        var report = File.ReadAllText(rig.Paths.Report);
        Assert.Contains("## Same code elsewhere, not changed", report);
        Assert.Contains("`Shop.Core/BulkOrders.cs:8`", report);
    }

    [Fact]
    public void A_fix_with_no_twin_reports_no_same_code()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Fix();
        rig.Check(Rig.Plan());
        Assert.Empty(FixLoop.Report(rig.Repo, Key)["sameCodeElsewhere"]!.AsArray());
        Assert.DoesNotContain("Same code elsewhere", File.ReadAllText(rig.Paths.Report));
    }

    [Fact]
    public void A_good_fix_passes_every_check_and_is_committed_on_the_branch()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Fix();
        var result = rig.Check(Rig.Plan());
        Assert.Equal("fixed", (string?)result["status"]);
        Assert.Equal("none", (string?)result["next"]!["action"]);
        var checks = rig.State["checks"]!.AsArray().Select(c => ((string)c!["name"]!, (string)c["result"]!)).ToList();
        // D461 added the second look before standards (the owner's decision): no value path here, so it's skipped.
        Assert.Equal([("plan", "passed"), ("files", "passed"), ("style", "skipped"), ("build", "passed"), ("tests", "passed"), ("test-reach", "passed"), ("second-look", "skipped"), ("standards", "skipped")], checks);
        Assert.Equal("fix: SHOP-1", rig.WtGit("log", "-1", "--format=%s").Trim());
        Assert.Equal([Service], rig.WtGit("diff", "--name-only", "HEAD~1", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        // Every command ran in the worktree, never the checkout.
        Assert.All(rig.Runner.Cwds, c => Assert.StartsWith(rig.Wt, c));
        Assert.Contains(rig.Runner.Commands, c => c.StartsWith("dotnet test", StringComparison.Ordinal) && c.Contains("--filter"));

        var plan = JsonNode.Parse(File.ReadAllText(rig.Paths.Plan))!;
        Assert.Equal(Place, (string?)plan["changes"]![0]!["point"]);
        Assert.DoesNotContain("Shop.Tests/ReceiptTests.cs", plan["changes"]![0]!["reach"]!.AsArray().Select(r => (string)r!));   // filled by code, tests left out
        Assert.Equal(rig.Base, (string?)plan["baseCommit"]);

        Assert.Equal([(null, "in-progress"), ("in-progress", "fixed")],
            Stangent.Core.State.StateChanges.History(rig.Root, Stangent.Core.State.StateKinds.FixRun, Key).Select(m => (m.From, m.To)));
        rig.Start(replace: true);   // a person starts it again
        Assert.Equal(("fixed", "in-progress"), Stangent.Core.State.StateChanges.History(rig.Root, Stangent.Core.State.StateKinds.FixRun, Key).Select(m => (m.From, m.To)).Last());
        rig.Prepare();
        rig.Fix();
        rig.Check(Rig.Plan());
        var run = FixLoop.Report(rig.Repo, Key);
        Assert.Equal("fixed", (string?)run["stop"]!["reason"]);
        Assert.Equal("claude-sonnet-5-5", (string?)run["model"]);
        Assert.Equal("medium", (string?)run["effort"]);
        Assert.Equal(0.9, (double)run["costUsd"]!, 6);   // the proof's 0.4 and the call's 0.5
        Assert.Equal(["proof", "fixer"], run["steps"]!.AsArray().Select(s => (string)s!["name"]!));
        var report = File.ReadAllText(rig.Paths.Report);
        Assert.Contains("# SHOP-1 · fixed", report);
        Assert.Contains("`Shop.Core/OrderService.cs` · `" + Place + "` · why: ticket \"" + Expected + "\"", report);
        Assert.Contains("never pushed", report);
        Assert.DoesNotContain("push", string.Join('\n', rig.Runner.Commands));
    }

    [Fact]
    public void A_made_up_quote_or_point_fails_the_plan_and_the_retry_is_told_why()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Fix();
        var plan = new JsonObject
        {
            ["changes"] = new JsonArray(
                Rig.Change(why: new JsonObject { ["kind"] = "ticket", ["quote"] = "Orders over 100 must be refused outright." }),
                Rig.Change(point: "OrderService.Cancel")),
        };
        var retry = rig.Check(plan, queuePass: false);
        Assert.Equal("retry", (string?)retry["status"]);
        Assert.Equal(2, (int)retry["round"]!);
        Assert.Equal("run", (string?)retry["next"]!["action"]);
        Assert.Equal(1.0, (double)retry["next"]!["limits"]!["maxBudgetUsd"]!);   // its own $1 again: $2.10 of the ticket's $3 is left
        var input = File.ReadAllText(rig.Paths.Input);
        Assert.Contains("# Your previous attempt (retry)", input);
        Assert.Contains("isn't in the ticket word for word", input);
        Assert.Contains("no point `OrderService.Cancel`", input);
        Assert.Empty(rig.Runner.Commands);   // nothing built or run after the plan failed

        rig.Check(plan, queuePass: false);
        Assert.Equal("check-failed", (string?)rig.State["stop"]!["reason"]);
        Assert.Equal("wip: SHOP-1 (stopped: check-failed)", rig.WtGit("log", "-1", "--format=%s").Trim());   // the edits stay on the branch
        FixLoop.Report(rig.Repo, Key);
        var report = File.ReadAllText(rig.Paths.Report);
        Assert.Contains("stopped: a check failed after the retry", report);
        Assert.Contains("## Last failed check: plan (round 2)", report);
    }

    [Fact]
    public void An_edit_outside_the_plans_reach_is_listed_and_fails_the_files_check()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Fix();
        rig.Edit("README.md", s => s + "\nFixed SHOP-1.\n");
        rig.Check(Rig.Plan(), queuePass: false);
        var files = rig.State["checks"]!.AsArray().Last()!;
        Assert.Equal(("files", "failed"), ((string)files["name"]!, (string)files["result"]!));
        Assert.Contains("README.md", (string)files["summary"]!);
        Assert.Equal(["README.md"], rig.State["outsideReach"]!.AsArray().Select(x => (string)x!));
    }

    [Fact]
    public void An_edited_proof_test_fails_the_files_check()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Edit(TestFile, s => s.Replace("Assert.True(order.NeedsApproval", "Assert.False(order.NeedsApproval"));
        rig.Check(Rig.Plan(), queuePass: false);
        var files = rig.State["checks"]!.AsArray().Last()!;
        Assert.Equal("failed", (string?)files["result"]);
        Assert.Contains("the proof's test", (string)files["summary"]!);
    }

    [Fact]
    public void A_test_that_still_fails_fails_the_tests_check()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Edit(Service, s => s.Replace("// The bug", "// Still the bug"));
        rig.Runner.Tests.Enqueue(Rig.Failure());
        rig.Runner.All = TestReportTests.Trx((TestName, "Failed", "Assert.True() Failure\nExpected: True\nActual:   False", ""));
        var result = rig.Check(Rig.Plan());
        Assert.Equal("retry", (string?)result["status"]);
        var tests = rig.State["checks"]!.AsArray().Last()!;
        Assert.Equal(("tests", "failed"), ((string)tests["name"]!, (string)tests["result"]!));
        Assert.StartsWith("same-failure", (string)tests["summary"]!);
    }

    [Fact]
    public void A_build_that_fails_stops_before_the_tests()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Fix();
        rig.Runner.BuildFails = "OrderService.cs(14,1): error CS1002: ; expected";
        rig.Check(Rig.Plan(), queuePass: false);
        var build = rig.State["checks"]!.AsArray().Last()!;
        Assert.Equal(("build", "failed"), ((string)build["name"]!, (string)build["result"]!));
        Assert.DoesNotContain(rig.Runner.Commands, c => c.StartsWith("dotnet test", StringComparison.Ordinal));
    }

    [Fact]
    public void A_graph_that_cant_be_rebuilt_leaves_test_reach_not_checked_never_passed()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Fix();
        rig.Rebuilt = (_, _) => throw new StangentException("dotnet_missing", "no dotnet here");
        var result = rig.Check(Rig.Plan());
        Assert.Equal("fixed", (string?)result["status"]);
        var reach = rig.State["checks"]!.AsArray().Last(c => (string?)c!["name"] == "test-reach")!;
        Assert.Equal(("test-reach", "not-checked"), ((string)reach["name"]!, (string)reach["result"]!));
        Assert.Contains("test reach not checked", (string)rig.State["stop"]!["detail"]!);
    }

    [Fact]
    public void A_test_that_reaches_no_planned_point_fails_test_reach()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Fix();
        rig.Rebuilt = (_, _) => Task.FromResult<CodeGraph?>(Graph("next", withProofTest: false));
        rig.Check(Rig.Plan());
        var reach = rig.State["checks"]!.AsArray().Last()!;
        Assert.Equal(("test-reach", "failed"), ((string)reach["name"]!, (string)reach["result"]!));
    }

    [Fact]
    public void A_call_that_hits_its_cap_stops_the_ticket_and_keeps_its_edits()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Fix();
        var result = rig.Check(null, Rig.Claude("error_max_turns", 30, 0.9), queuePass: false);
        Assert.Equal("cap-hit", (string?)result["status"]);
        Assert.Equal("wip: SHOP-1 (stopped: cap-hit)", rig.WtGit("log", "-1", "--format=%s").Trim());
        Assert.Empty(rig.State["checks"]!.AsArray());
        FixLoop.Report(rig.Repo, Key);
        Assert.Contains("stopped: cap hit", File.ReadAllText(rig.Paths.Report));
    }

    [Fact]
    public void A_fixer_that_gives_up_with_no_edits_stops_with_its_reason()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Check(new JsonObject { ["changes"] = new JsonArray(), ["gaveUp"] = "The limit comes from a setting outside this repo." }, queuePass: false);
        Assert.Equal("gave-up", (string?)rig.State["stop"]!["reason"]);
        FixLoop.Report(rig.Repo, Key);
        var report = File.ReadAllText(rig.Paths.Report);
        Assert.Contains("No edits: The limit comes from a setting outside this repo.", report);
        Assert.Equal("test: reproduce SHOP-1", rig.WtGit("log", "-1", "--format=%s").Trim());
    }

    // ---- D447 (c): the fixer's way out for a wrong test ----

    static JsonObject TestWrong(string test = TestName, int line = 12, string quote = Expected, string kind = "ticket", string? section = null)
    {
        var claim = new JsonObject
        {
            ["test"] = test, ["line"] = line, ["why"] = "The test expects the opposite of what the ticket says.", ["kind"] = kind, ["quote"] = quote,
        };
        if (section is not null) claim["section"] = section;
        return new JsonObject { ["changes"] = new JsonArray(), ["testWrong"] = claim };
    }

    [Fact]
    public void D447_a_test_wrong_claim_that_checks_out_stops_the_ticket_test_disputed_with_nothing_kept()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare("ticket");
        var testBefore = File.ReadAllText(Path.Combine(rig.Wt, TestFile));
        var result = rig.Check(TestWrong(), queuePass: false);

        Assert.Equal("test-disputed", (string?)result["status"]);
        Assert.Equal("none", (string?)result["next"]!["action"]);
        var check = Assert.Single(rig.State["checks"]!.AsArray());
        Assert.Equal(("plan", "passed"), ((string?)check!["name"], (string?)check["result"]));
        // Nothing kept or changed: no commit after the proof's test, the test as it was, no build or test run.
        Assert.Equal("test: reproduce SHOP-1", rig.WtGit("log", "-1", "--format=%s").Trim());
        Assert.Equal(testBefore, File.ReadAllText(Path.Combine(rig.Wt, TestFile)));
        Assert.Empty(rig.Runner.Commands);
        Assert.Equal(("in-progress", "test-disputed"),
            Stangent.Core.State.StateChanges.History(rig.Root, Stangent.Core.State.StateKinds.FixRun, Key).Select(m => (m.From, m.To)).Last());

        var run = FixLoop.Report(rig.Repo, Key);
        var d = run["testDisputed"]!;
        Assert.Equal((TestName, TestFile, 12, "ticket", Expected), ((string?)d["test"], (string?)d["file"], (int)d["line"]!, (string?)d["kind"], (string?)d["quote"]));
        Assert.StartsWith("Assert.True(order.NeedsApproval", (string?)d["lineText"]);
        var report = File.ReadAllText(rig.Paths.Report);
        Assert.Contains("stopped: the fixer says the test is wrong, for a person to confirm", report);
        Assert.Contains("## The test is disputed (D447)", report);
        Assert.Contains($"`{TestFile}:12`", report);
        Assert.Contains($"quoted from the ticket:** \"{Expected}\"", report);
        Assert.Contains("No agent changes the test.", report);
        Assert.Contains("No edits: the fixer says the test is wrong (below).", report);

        // A person may start again (D447: the person, having changed the test, runs the fix again).
        rig.Start(replace: true);
        Assert.Equal(("test-disputed", "in-progress"),
            Stangent.Core.State.StateChanges.History(rig.Root, Stangent.Core.State.StateKinds.FixRun, Key).Select(m => (m.From, m.To)).Last());
    }

    [Fact]
    public void D447_a_claim_code_cant_check_fails_the_plan_check_and_the_retry_may_make_a_good_one()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare("ticket");
        rig.Fix();   // an edit left in the worktree
        var bad = TestWrong(test: "Shop.Tests.ReceiptTests.A_paid_order_says_paid", quote: "Orders over 100 never need approval at all.");
        bad["changes"] = new JsonArray(Rig.Change());
        bad["gaveUp"] = "and giving up too";
        var result = rig.Check(bad, queuePass: false);

        Assert.Equal("retry", (string?)result["status"]);
        var check = rig.State["checks"]!.AsArray().Last()!;
        Assert.Equal(("plan", "failed"), ((string?)check["name"], (string?)check["result"]));
        Assert.StartsWith("the test-wrong claim has 5 problem(s)", (string?)check["summary"]);
        var output = File.ReadAllText(Path.Combine(rig.Root, (string)check["output"]!));
        Assert.Contains("a test-wrong answer makes no change", output);
        Assert.Contains("a test-wrong claim or gaveUp, not both", output);
        Assert.Contains($"the worktree has edits ({Service})", output);
        Assert.Contains($"isn't the proof's test `{TestName}`", output);
        Assert.Contains("isn't in the ticket word for word", output);
        Assert.Contains("the test-wrong claim has 5 problem(s)", File.ReadAllText(rig.Paths.Input));
        Assert.Empty(rig.Runner.Commands);

        // The retry undoes its edit and makes a claim that checks out.
        rig.WtGit("checkout", "--", Service);
        Assert.Equal("test-disputed", (string?)rig.Check(TestWrong(), queuePass: false)["status"]);
        Assert.Equal("test: reproduce SHOP-1", rig.WtGit("log", "-1", "--format=%s").Trim());
    }

    [Fact]
    public void D447_the_line_must_be_a_line_of_the_test_and_an_fsd_quote_needs_the_bundle()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare("ticket");
        rig.Check(TestWrong(line: 3), queuePass: false);   // blank
        Assert.Contains("line 3 of `Shop.Tests/OrderLimitTests.cs` is blank", (string?)rig.State["checks"]!.AsArray().Last()!["summary"]);

        var result = rig.Check(TestWrong(line: 99, kind: "fsd", section: "orders-1"), queuePass: false);
        Assert.Equal("check-failed", (string?)result["status"]);
        var output = File.ReadAllText(Path.Combine(rig.Root, (string)rig.State["checks"]!.AsArray().Last()!["output"]!));
        Assert.Contains("has 14 line(s), so there's no line 99", output);
        Assert.Contains("an FSD reason needs the bundle", output);
        var run = FixLoop.Report(rig.Repo, Key);
        Assert.Null(run["testDisputed"]);
        Assert.DoesNotContain("The test is disputed", File.ReadAllText(rig.Paths.Report));
    }

    // ---- D447 (a): the bug reproducer writes and corrects only its own new test ----

    const string Receipts = "Shop.Tests/ReceiptTests.cs";
    const string AddedName = "Shop.Tests.ReceiptTests.Orders_over_100_wait_for_approval";

    /// <summary>The reproducer's test added to the existing <c>ReceiptTests.cs</c>, its assertion on line 15.</summary>
    static string WithAddedTest(string existing) => existing.TrimEnd('\n')[..^1].TrimEnd('\n') + """


            [Fact]
            public void Orders_over_100_wait_for_approval()
            {
                var order = new OrderService().Place(150);
                Assert.True(order.NeedsApproval, "an order of 150 was placed without approval");
            }
        }

        """;

    static RunStep Reproducer(Rig rig, string testFile, string testName, int line, bool queueRun)
    {
        File.WriteAllText(Path.Combine(rig.Root, ".stangent", "tickets", Key, "prove", "output.json"), new JsonObject
        {
            ["outcome"] = "test-written", ["target"] = "dotnet:Shop.Tests/Shop.Tests.csproj", ["testFile"] = testFile, ["testName"] = testName,
            ["assertion"] = new JsonObject { ["line"] = line, ["text"] = "Assert.True(order.NeedsApproval, \"an order of 150 was placed without approval\");" },
            ["expectedQuote"] = Expected, ["actualQuote"] = "An order of 150 is placed without approval.", ["shows"] = "Expected: True",
        }.ToJsonString());
        if (queueRun)
        {
            rig.Runner.Tests.Enqueue(TestReportTests.Trx((testName, "Failed", "Assert.True() Failure\nExpected: True\nActual:   False",
                $"   at {testName}() in /ci/{testFile}:line {line}")));
            rig.Runner.All = TestReportTests.Trx((testName, "Failed", "x", ""));
        }
        var claude = JsonNode.Parse("""{"type":"result","subtype":"success","num_turns":5,"rounds":5,"total_cost_usd":0.4}""");
        return BugProof.CheckAsync(rig.Repo, Key, claude, rig.Runner, TestContext.Current.CancellationToken).GetAwaiter().GetResult();
    }

    [Fact]
    public void D447_the_reproducer_may_add_its_test_to_an_existing_file_but_never_change_an_existing_line_or_file()
    {
        using var rig = new Rig(reproduce: false);
        // A person's own uncommitted change before the step: theirs, so it passes.
        File.AppendAllText(Path.Combine(rig.Root, "Shop.Tests/Shop.Tests.csproj"), "<!-- local -->\n");
        BugProof.Prepare(rig.Repo, TicketContext.Load(rig.Repo), Key, null);
        var existing = File.ReadAllText(Path.Combine(rig.Root, Receipts));
        // The first try changes the existing test's expected value and the code under test too.
        File.WriteAllText(Path.Combine(rig.Root, Receipts), WithAddedTest(existing).Replace("\"paid 20\"", "\"paid 21\""));
        File.AppendAllText(Path.Combine(rig.Root, Service), "\n// touched\n");
        var first = Reproducer(rig, Receipts, AddedName, 15, queueRun: false);

        Assert.Equal("retry", first.Status);
        Assert.Contains(first.Errors!, e => e.Contains($"`{Receipts}` already existed, and its line 9 was changed or removed", StringComparison.Ordinal) && e.Contains("paid 20", StringComparison.Ordinal));
        Assert.Contains(first.Errors!, e => e.StartsWith($"`{Service}` is an existing file and was changed", StringComparison.Ordinal));
        Assert.DoesNotContain(first.Errors!, e => e.Contains("Shop.Tests.csproj", StringComparison.Ordinal));
        Assert.Empty(rig.Runner.Commands);   // refused before any run

        // The retry undoes both and keeps only its own added test: reproduced.
        File.WriteAllText(Path.Combine(rig.Root, Receipts), WithAddedTest(existing));
        rig.Git("checkout", "--", Service);
        Assert.Equal("recorded", Reproducer(rig, Receipts, AddedName, 15, queueRun: true).Status);
        Assert.Equal("reproduced", (string?)BugProof.Load(new TicketPaths(rig.Root, Key))!["outcome"]);
    }

    [Fact]
    public void D447_the_reproducer_may_not_add_lines_inside_an_existing_tests_body()
    {
        using var rig = new Rig(reproduce: false);
        // An existing test of several lines, committed, and a graph built at that commit.
        File.WriteAllText(Path.Combine(rig.Root, Receipts), """
            using Shop.Core;
            using Xunit;

            namespace Shop.Tests;

            public class ReceiptTests
            {
                [Fact]
                public void A_paid_order_says_paid()
                {
                    var receipt = new Receipts().For(new Order(20, false));
                    Assert.Equal("paid 20", receipt);
                }
            }

            """);
        rig.Git("commit", "-q", "-am", "a longer receipt test");
        var head = rig.Git("rev-parse", "HEAD").Trim();
        var graph = Graph(head, withProofTest: false);
        var f = graph.Fragments["project:all"];
        var old = f.Nodes.First(n => n.File == Receipts);
        f.Nodes.Remove(old);
        f.Nodes.Add(old with { Line = 9, EndLine = 13 });
        GraphStore.Save(graph, GraphStore.PathFor(rig.Repo));

        BugProof.Prepare(rig.Repo, TicketContext.Load(rig.Repo), Key, null);
        var existing = File.ReadAllText(Path.Combine(rig.Root, Receipts));
        // Its own new file, plus a line slipped in before the existing test's assertion.
        File.WriteAllText(Path.Combine(rig.Root, TestFile), File.ReadAllText(Path.Combine(Fixture, "proof", "OrderLimitTests.cs")));
        File.WriteAllText(Path.Combine(rig.Root, Receipts), existing.Replace("        Assert.Equal(\"paid 20\"", "        receipt = \"paid 20\";\n        Assert.Equal(\"paid 20\""));
        var first = Reproducer(rig, TestFile, TestName, 12, queueRun: false);
        Assert.Equal("retry", first.Status);
        Assert.Contains(first.Errors!, e => e.StartsWith($"`{Receipts}` is an existing file and was changed", StringComparison.Ordinal));

        // In its own test's file the same insertion is still refused: inside an existing test's body.
        var added = WithAddedTest(existing).Replace("        Assert.Equal(\"paid 20\"", "        receipt = \"paid 20\";\n        Assert.Equal(\"paid 20\"");
        File.WriteAllText(Path.Combine(rig.Root, Receipts), added);
        File.Delete(Path.Combine(rig.Root, TestFile));
        var line = added.Split('\n').ToList().FindIndex(l => l.Contains("an order of 150 was placed", StringComparison.Ordinal)) + 1;
        var second = Reproducer(rig, Receipts, AddedName, line, queueRun: false);
        Assert.Equal("failed", second.Status);
        Assert.Contains(second.Errors!, e => e.Contains("inside the existing test `ReceiptTests.A_paid_order_says_paid` (lines 9–13)", StringComparison.Ordinal));
    }

    [Fact]
    public void D447_a_line_slipped_in_as_the_first_statement_of_a_test_whose_body_opens_on_its_signature_is_refused()
    {
        using var rig = new Rig(reproduce: false);
        // The brace on the signature line, as a JS or TS test has it (`test('x', () => {`): its first statement follows line 9.
        File.WriteAllText(Path.Combine(rig.Root, Receipts), """
            using Shop.Core;
            using Xunit;

            namespace Shop.Tests;

            public class ReceiptTests
            {
                [Fact]
                public void A_paid_order_says_paid() {
                    var receipt = new Receipts().For(new Order(20, false));
                    Assert.Equal("paid 20", receipt);
                }
            }

            """);
        rig.Git("commit", "-q", "-am", "a receipt test with its brace on the signature line");
        var graph = Graph(rig.Git("rev-parse", "HEAD").Trim(), withProofTest: false);
        var f = graph.Fragments["project:all"];
        var old = f.Nodes.First(n => n.File == Receipts);
        f.Nodes.Remove(old);
        f.Nodes.Add(old with { Line = 9, EndLine = 12 });
        GraphStore.Save(graph, GraphStore.PathFor(rig.Repo));

        BugProof.Prepare(rig.Repo, TicketContext.Load(rig.Repo), Key, null);
        var existing = File.ReadAllText(Path.Combine(rig.Root, Receipts));
        var added = WithAddedTest(existing).Replace("says_paid() {\n", "says_paid() {\n        return;\n");
        File.WriteAllText(Path.Combine(rig.Root, Receipts), added);
        var line = added.Split('\n').ToList().FindIndex(l => l.Contains("an order of 150 was placed", StringComparison.Ordinal)) + 1;
        var first = Reproducer(rig, Receipts, AddedName, line, queueRun: false);
        Assert.Equal("retry", first.Status);
        Assert.Contains(first.Errors!, e => e.Contains("lines were added after line 9, inside the existing test `ReceiptTests.A_paid_order_says_paid` (lines 9–12)", StringComparison.Ordinal));

        // Without the slipped-in line, its own added test passes.
        File.WriteAllText(Path.Combine(rig.Root, Receipts), WithAddedTest(existing));
        line = WithAddedTest(existing).Split('\n').ToList().FindIndex(l => l.Contains("an order of 150 was placed", StringComparison.Ordinal)) + 1;
        Assert.Equal("recorded", Reproducer(rig, Receipts, AddedName, line, queueRun: true).Status);
    }

    [Fact]
    public void An_fsd_reason_needs_the_bundle_and_a_test_reason_a_real_test()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare("ticket");
        rig.Fix();
        var plan = new JsonObject
        {
            ["changes"] = new JsonArray(
                Rig.Change(why: new JsonObject { ["kind"] = "fsd", ["section"] = "orders-1", ["quote"] = "Orders over 100 wait for approval." }),
                Rig.Change(why: new JsonObject { ["kind"] = "test", ["test"] = "Shop.Tests.Nope.Missing" }),
                Rig.Change(why: new JsonObject { ["kind"] = "test", ["test"] = TestName, ["quote"] = "two reasons" })),
        };
        rig.Check(plan, queuePass: false);
        var output = File.ReadAllText(Path.Combine(rig.Root, (string)rig.State["checks"]!.AsArray().Last()!["output"]!));
        Assert.Contains("an FSD reason needs the bundle", output);
        Assert.Contains("`Shop.Tests.Nope.Missing` isn't a test", output);
        Assert.Contains("one reason only", output);
        Assert.DoesNotContain("changes[2].why: `", output);   // the proof's test name itself is a real test
    }

    [Fact]
    public void An_existing_test_is_never_the_fixs_to_change()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Fix();
        rig.Edit("Shop.Tests/ReceiptTests.cs", s => s.Replace("paid 20", "paid 21"));
        // Not in the plan: outside reach, since a test reaching the change isn't reach.
        rig.Check(Rig.Plan(), queuePass: false);
        Assert.Equal(("files", "failed"), ((string)rig.State["checks"]!.AsArray().Last()!["name"]!, (string)rig.State["checks"]!.AsArray().Last()!["result"]!));
        // Planned: refused as a plan.
        var plan = new JsonObject { ["changes"] = new JsonArray(Rig.Change(), Rig.Change("Shop.Tests/ReceiptTests.cs", "ReceiptTests.A_paid_order_says_paid")) };
        rig.Check(plan, queuePass: false);
        var last = rig.State["checks"]!.AsArray().Last()!;
        Assert.Equal(("plan", "failed"), ((string)last["name"]!, (string)last["result"]!));
        Assert.Contains("holds tests", (string)last["summary"]!);
    }

    [Fact]
    public void Other_tests_that_werent_checked_fail_the_tests_check()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Fix();
        rig.Runner.Tests.Enqueue(Rig.Pass());
        rig.Runner.All = null;   // the full run left no report: nothing is known about the other tests
        rig.Check(Rig.Plan());
        var tests = rig.State["checks"]!.AsArray().Last()!;
        Assert.Equal(("tests", "failed"), ((string)tests["name"]!, (string)tests["result"]!));
        Assert.Contains("weren't checked", (string)tests["summary"]!);
    }

    [Fact]
    public void The_records_match_their_contracts()
    {
        using var rig = new Rig();
        rig.Start();
        rig.Prepare();
        rig.Fix();
        rig.Check(Rig.Plan());
        FixLoop.Report(rig.Repo, Key);
        Assert.Empty(SchemaRegistry.Embedded.Validate(FixLoop.PlanSchema, File.ReadAllText(rig.Paths.Plan)));
        Assert.Empty(SchemaRegistry.Embedded.Validate(FixLoop.RunSchema, File.ReadAllText(rig.Paths.AgentRun)));
        Assert.Empty(SchemaRegistry.Embedded.Validate(FixLoop.OutputSchema, Rig.Plan().ToJsonString()));
    }

    /// <summary>Stands in for dotnet: canned reports written where the command asks, and where each command ran.</summary>
    // ---- D426: a feature through the same loop, slice by slice ----

    const string FeatureFile = "Shop.Tests/ApprovalFeatureTests.cs";
    const string WaitsTest = "Shop.Tests.ApprovalFeatureTests.An_order_over_the_limit_waits";
    const string ReceiptTest = "Shop.Tests.ApprovalFeatureTests.A_waiting_order_says_so_on_its_receipt";

    /// <summary>Approved acceptance tests, two criteria in the unit target, in two slices: since D452 `feature slices`
    /// makes one slice per feature, so the two-slice file is written as a harness would, for the loop's slice-by-slice
    /// machinery, which stays.</summary>
    static void ApprovedFeature(Rig rig)
    {
        var record = ApprovedTests(rig);
        var target = record["tests"]![0]!["target"]!.DeepClone();
        var slices = new JsonObject
        {
            ["schemaVersion"] = 1, ["key"] = Key, ["testsHash"] = Stangent.Tickets.Feature.FeatureSlices.TestsHash(record),
            ["slices"] = new JsonArray(
                new JsonObject { ["n"] = 1, ["level"] = "unit", ["target"] = target.DeepClone(), ["criterion"] = Expected, ["tests"] = new JsonArray(1), ["files"] = null },
                new JsonObject { ["n"] = 2, ["level"] = "unit", ["target"] = target.DeepClone(), ["criterion"] = "An order of 150 is placed without approval.", ["tests"] = new JsonArray(2), ["files"] = null }),
            ["waves"] = new JsonArray(new JsonArray(1), new JsonArray(2)),
        };
        Assert.Empty(SchemaRegistry.Embedded.Validate(Stangent.Tickets.Feature.FeatureSlices.Schema, slices.ToJsonString()));
        File.WriteAllText(Stangent.Tickets.Feature.FeatureSlices.File(new TicketPaths(rig.Root, Key)), slices.ToJsonString());
    }

    /// <summary>The approved acceptance tests, as `feature approve` leaves them; <paramref name="secondTarget"/> puts the
    /// second test in another test target.</summary>
    static JsonObject ApprovedTests(Rig rig, JsonObject? secondTarget = null)
    {
        File.WriteAllText(Path.Combine(rig.Root, FeatureFile), """
            using Shop.Core;
            using Xunit;
            namespace Shop.Tests;
            public class ApprovalFeatureTests
            {
                [Fact]
                public void An_order_over_the_limit_waits() => Assert.True(new OrderService().Place(150).NeedsApproval);
                [Fact]
                public void A_waiting_order_says_so_on_its_receipt() => Assert.Equal("waiting for approval", new Receipts().For(new OrderService().Place(150)));
            }
            """);
        var target = new TestTarget("dotnet:Shop.Tests/Shop.Tests.csproj", TestTarget.Unit, "dotnet", "Shop.Tests", "Shop.Tests/Shop.Tests.csproj", ["*.cs"], []).ToJson();
        JsonObject Test(int n, string name, int line, string criterion, JsonObject? spec = null) => new()
        {
            ["n"] = n, ["criterion"] = criterion, ["level"] = spec is null ? "unit" : "integration", ["target"] = (string)(spec ?? target)["id"]!, ["targetSpec"] = (spec ?? target).DeepClone(),
            ["testFile"] = FeatureFile, ["testName"] = name, ["assertion"] = new JsonObject { ["line"] = line, ["text"] = "x" }, ["shows"] = "Expected: True", ["why"] = "a rule",
            ["runs"] = new JsonArray(new JsonObject { ["result"] = "failed-on-assertion", ["message"] = "Assert.True() Failure" }),
            ["hash"] = BugProof.TestHash(rig.Root, FeatureFile),
        };
        var record = new JsonObject
        {
            ["schemaVersion"] = 1, ["key"] = Key, ["status"] = "approved", ["commit"] = rig.Base, ["approvedBy"] = "Pat Developer", ["approvedOn"] = "2026-11-20",
            ["tests"] = new JsonArray(Test(1, WaitsTest, 7, Expected), Test(2, ReceiptTest, 9, "An order of 150 is placed without approval.", secondTarget)),
            ["baseline"] = new JsonObject { ["dotnet:Shop.Tests/Shop.Tests.csproj"] = new JsonArray() },
        };
        Assert.Empty(SchemaRegistry.Embedded.Validate(Stangent.Tickets.Feature.AcceptanceTests.Schema, record.ToJsonString()));
        File.WriteAllText(Stangent.Tickets.Feature.AcceptanceTests.File(new TicketPaths(rig.Root, Key)), record.ToJsonString());
        return record;
    }

    [Fact]
    public async Task D452_a_feature_is_one_slice_and_its_fixer_gets_every_target_its_tests_run_in()
    {
        using var rig = new Rig(reproduce: false);
        var it = new TestTarget("dotnet:Shop.IntegrationTests/Shop.IntegrationTests.csproj", TestTarget.Unit, "dotnet", "Shop.IntegrationTests", "Shop.IntegrationTests/Shop.IntegrationTests.csproj", ["*.cs"], []).ToJson();
        ApprovedTests(rig, it);
        var slices = Stangent.Tickets.Feature.FeatureSlices.Build(rig.Repo, Key, null);
        var only = Assert.Single(slices["slices"]!.AsArray())!;
        Assert.Equal(("integration", "dotnet:Shop.Tests/Shop.Tests.csproj"), ((string)only["level"]!, (string)only["target"]!));
        Assert.Equal([1, 2], only["tests"]!.AsArray().Select(x => (int)x!));
        Assert.Equal("[[1]]", slices["waves"]!.ToJsonString());

        FixLoop.StartFeature(rig.Repo, Key, null, false);
        var paths = new FixPaths(rig.Root, Key, feature: true);
        var prepared = FixLoop.Prepare(rig.Repo, Key, "files");
        Assert.Contains("slice 1 of 1", File.ReadAllText(paths.Input));
        var allowed = prepared["next"]!["limits"]!["allowedTools"]!.AsArray().Select(x => (string)x!).ToList();
        Assert.Contains(allowed, a => a.Contains("dotnet test 'Shop.Tests/Shop.Tests.csproj'", StringComparison.Ordinal) || a.Contains("dotnet test Shop.Tests/Shop.Tests.csproj", StringComparison.Ordinal));
        Assert.Contains(allowed, a => a.Contains("Shop.IntegrationTests/Shop.IntegrationTests.csproj", StringComparison.Ordinal));
        Assert.Contains("Shop.IntegrationTests/Shop.IntegrationTests.csproj", File.ReadAllText(paths.Input));
        if (Directory.Exists(paths.Worktree)) rig.Git("worktree", "remove", "--force", paths.Worktree);
    }

    /// <summary>The worktree's graph after the slice: the acceptance tests reach the code they call.</summary>
    static CodeGraph FeatureGraph()
    {
        var g = Graph("next", withProofTest: false);
        var f = g.Fragments["project:all"];
        const string tests = "project:Shop.Tests/Shop.Tests.csproj", receipt = "Shop.Core|M:Shop.Core.Receipts.For(Shop.Core.Order)";
        const string waits = "Shop.Tests|M:Shop.Tests.ApprovalFeatureTests.An_order_over_the_limit_waits", says = "Shop.Tests|M:Shop.Tests.ApprovalFeatureTests.A_waiting_order_says_so_on_its_receipt";
        f.Nodes.Add(new Node(waits, NodeKind.Method, "ApprovalFeatureTests.An_order_over_the_limit_waits", tests, FeatureFile, 7, 7, IsTest: true));
        f.Nodes.Add(new Node(says, NodeKind.Method, "ApprovalFeatureTests.A_waiting_order_says_so_on_its_receipt", tests, FeatureFile, 9, 9, IsTest: true));
        f.Edges.Add(new Edge(waits, Place, EdgeKind.Calls, Label.Certain));
        f.Edges.Add(new Edge(says, receipt, EdgeKind.Calls, Label.Certain));
        f.Edges.Add(new Edge(says, Place, EdgeKind.Calls, Label.Certain));
        return g;
    }

    [Fact]
    public async Task D426_a_feature_is_built_slice_by_slice_on_its_own_branch_with_its_approved_tests_frozen()
    {
        using var rig = new Rig(reproduce: false);
        ApprovedFeature(rig);
        var started = FixLoop.StartFeature(rig.Repo, Key, null, false);
        var paths = new FixPaths(rig.Root, Key, feature: true);
        Assert.Equal("stangent/feature-" + Key, (string)started["branch"]!);
        Assert.StartsWith("test: acceptance tests for " + Key, rig.Git("-C", paths.Worktree, "log", "-1", "--format=%s").Trim());
        Assert.True(FixPaths.For(rig.Root, Key).Feature);

        // Slice 1: its test passes, nothing else newly fails, the test reaches the planned point.
        var prepared = FixLoop.Prepare(rig.Repo, Key, "files");
        Assert.Equal(1, (int)prepared["slice"]!);
        var input = File.ReadAllText(paths.Input);
        Assert.Contains("slice 1 of 2", input);
        Assert.Contains(WaitsTest.Split('.')[^1], input);
        var limits = prepared["next"]!["limits"]!["disallowedTools"]!.AsArray().Select(x => (string)x!).ToList();
        Assert.Contains(limits, l => l.EndsWith(FeatureFile + ")", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(paths.Worktree, Service), File.ReadAllText(Path.Combine(paths.Worktree, Service)).Replace("total > ApprovalLimit * 10", "total > ApprovalLimit"));
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((WaitsTest, "Passed", null, null)));
        // Before slice 2's fixer, code runs slice 2's test: still failing, so there's work for it.
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((ReceiptTest, "Failed", "Assert.Equal() Failure", $"   at x in /ci/{FeatureFile}:line 9")));
        rig.Runner.All = TestReportTests.Trx((WaitsTest, "Passed", null, null), (ReceiptTest, "Failed", "later slice", ""), ("Shop.Tests.ReceiptTests.A_paid_order_says_paid", "Passed", null, null));
        rig.Rebuilt = (_, _) => Task.FromResult<CodeGraph?>(FeatureGraph());
        Directory.CreateDirectory(paths.Work);
        File.WriteAllText(paths.Output, Rig.Plan().ToJsonString());
        var one = await FixLoop.CheckAsync(rig.Repo, Key, Rig.Claude(), rig.Runner, (r, ct) => rig.Rebuilt(r, ct), TestContext.Current.CancellationToken);
        Assert.Equal("slice-done", (string)one["status"]!);
        Assert.Equal("prepare", (string)one["next"]!["action"]!);
        Assert.StartsWith("feat: " + Key + " slice 1", rig.Git("-C", paths.Worktree, "log", "-1", "--format=%s").Trim());

        // Slice 2: its own test, and slice 1's still passing; an edited acceptance test would fail check 2.
        FixLoop.Prepare(rig.Repo, Key, "files");
        File.AppendAllText(Path.Combine(paths.Worktree, Service), "\n// the receipt reads the flag\n");
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((WaitsTest, "Passed", null, null)));
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((ReceiptTest, "Passed", null, null)));
        rig.Runner.All = TestReportTests.Trx((WaitsTest, "Passed", null, null), (ReceiptTest, "Passed", null, null));
        File.WriteAllText(paths.Output, Rig.Plan().ToJsonString());
        var two = await FixLoop.CheckAsync(rig.Repo, Key, Rig.Claude(), rig.Runner, (r, ct) => rig.Rebuilt(r, ct), TestContext.Current.CancellationToken);
        Assert.Equal("fixed", (string)two["stop"]!["reason"]!);
        Assert.Empty(rig.Runner.Tests);

        var run = FixLoop.Report(rig.Repo, Key);
        Assert.Equal(2, (int)run["schemaVersion"]!);
        Assert.Equal("feature", (string)run["mode"]!);
        Assert.All(run["slices"]!.AsArray(), s => Assert.True((bool)s!["done"]!));
        if (Directory.Exists(paths.Worktree)) rig.Git("worktree", "remove", "--force", paths.Worktree);
    }

    [Fact]
    public async Task D447_a_feature_may_dispute_only_its_current_slices_acceptance_test()
    {
        using var rig = new Rig(reproduce: false);
        ApprovedFeature(rig);
        FixLoop.StartFeature(rig.Repo, Key, null, false);
        var paths = new FixPaths(rig.Root, Key, feature: true);
        FixLoop.Prepare(rig.Repo, Key, "ticket");
        Directory.CreateDirectory(paths.Work);
        async Task<JsonObject> Check(JsonObject plan)
        {
            File.WriteAllText(paths.Output, plan.ToJsonString());
            return await FixLoop.CheckAsync(rig.Repo, Key, Rig.Claude(), rig.Runner, (r, ct) => rig.Rebuilt(r, ct), TestContext.Current.CancellationToken);
        }

        // Slice 2's test isn't this round's to dispute.
        Assert.Equal("retry", (string?)(await Check(TestWrong(test: ReceiptTest, line: 9)))["status"]);
        var state = FixLoop.Load(paths)!;
        Assert.Contains("isn't one of slice 1's acceptance tests", (string?)state["checks"]!.AsArray().Last()!["summary"]);

        var done = await Check(TestWrong(test: WaitsTest, line: 7));
        Assert.Equal("test-disputed", (string?)done["stop"]!["reason"]);
        var run = FixLoop.Report(rig.Repo, Key);
        Assert.Equal(2, (int)run["schemaVersion"]!);
        Assert.Equal(FeatureFile, (string?)run["testDisputed"]!["file"]);
        Assert.Empty(rig.Runner.Commands);
        Assert.StartsWith("test: acceptance tests for " + Key, rig.Git("-C", paths.Worktree, "log", "-1", "--format=%s").Trim());
        if (Directory.Exists(paths.Worktree)) rig.Git("worktree", "remove", "--force", paths.Worktree);
    }

    [Fact]
    public async Task D426_a_later_slice_already_green_is_skipped_by_code_with_no_fixer_call()
    {
        using var rig = new Rig(reproduce: false);
        ApprovedFeature(rig);
        FixLoop.StartFeature(rig.Repo, Key, null, false);
        var paths = new FixPaths(rig.Root, Key, feature: true);
        FixLoop.Prepare(rig.Repo, Key, "files");
        File.WriteAllText(Path.Combine(paths.Worktree, Service), File.ReadAllText(Path.Combine(paths.Worktree, Service)).Replace("total > ApprovalLimit * 10", "total > ApprovalLimit"));
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((WaitsTest, "Passed", null, null)));
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((ReceiptTest, "Passed", null, null)));   // slice 1's fix made slice 2 pass too
        rig.Runner.All = TestReportTests.Trx((WaitsTest, "Passed", null, null), (ReceiptTest, "Passed", null, null));
        rig.Rebuilt = (_, _) => Task.FromResult<CodeGraph?>(FeatureGraph());
        Directory.CreateDirectory(paths.Work);
        File.WriteAllText(paths.Output, Rig.Plan().ToJsonString());
        var done = await FixLoop.CheckAsync(rig.Repo, Key, Rig.Claude(), rig.Runner, (r, ct) => rig.Rebuilt(r, ct), TestContext.Current.CancellationToken);
        Assert.Equal("fixed", (string)done["stop"]!["reason"]!);
        Assert.Contains("slice(s) 2 already passed with no edit", (string)done["stop"]!["detail"]!);
        Assert.Single(FixLoop.Load(paths)!["calls"]!.AsArray());
        if (Directory.Exists(paths.Worktree)) rig.Git("worktree", "remove", "--force", paths.Worktree);
    }

    // D477: a guard is committed and frozen with the acceptance tests, named in the fixer's input, and every slice must
    // keep it passing.
    [Fact]
    public async Task D477_a_guard_is_frozen_with_the_tests_named_to_the_fixer_and_every_slice_must_keep_it_passing()
    {
        const string guardFile = "Shop.Tests/KeepFeatureTests.cs", guardTest = "Shop.Tests.KeepFeatureTests.A_small_order_goes_straight_through";
        using var rig = new Rig(reproduce: false);
        ApprovedFeature(rig);
        File.WriteAllText(Path.Combine(rig.Root, guardFile), "using Shop.Core;\nusing Xunit;\nnamespace Shop.Tests;\npublic class KeepFeatureTests\n{\n    [Fact]\n    public void A_small_order_goes_straight_through() => Assert.False(new OrderService().Place(5).NeedsApproval);\n}\n");
        var tpaths = new TicketPaths(rig.Root, Key);
        var record = Stangent.Tickets.Feature.AcceptanceTests.Load(tpaths)!;
        var first = record["tests"]![0]!;
        record["guards"] = new JsonArray(new JsonObject
        {
            ["n"] = 3, ["keeps"] = "an order of 5 still goes through without approval", ["level"] = "unit", ["target"] = (string)first["target"]!, ["targetSpec"] = first["targetSpec"]!.DeepClone(),
            ["testFile"] = guardFile, ["testName"] = guardTest, ["why"] = "a rule", ["runs"] = new JsonArray(new JsonObject { ["result"] = "passed" }),
            ["hash"] = BugProof.TestHash(rig.Root, guardFile),
        });
        Assert.Empty(SchemaRegistry.Embedded.Validate(Stangent.Tickets.Feature.AcceptanceTests.Schema, record.ToJsonString()));
        File.WriteAllText(Stangent.Tickets.Feature.AcceptanceTests.File(tpaths), record.ToJsonString());
        // The slices were built before the guard: stale until built again.
        Assert.Equal("stale_slices", Assert.Throws<StangentException>(() => FixLoop.StartFeature(rig.Repo, Key, null, false)).Code);
        var slicesFile = Stangent.Tickets.Feature.FeatureSlices.File(tpaths);
        var slices = JsonNode.Parse(File.ReadAllText(slicesFile))!.AsObject();
        slices["testsHash"] = Stangent.Tickets.Feature.FeatureSlices.TestsHash(record);
        File.WriteAllText(slicesFile, slices.ToJsonString());

        var started = FixLoop.StartFeature(rig.Repo, Key, null, false);
        Assert.Equal((2, 1), ((int)started["tests"]!, (int)started["guards"]!));
        var paths = new FixPaths(rig.Root, Key, feature: true);
        Assert.Contains(guardFile, rig.Git("-C", paths.Worktree, "show", "--name-only", "--format=", "HEAD"));
        var prepared = FixLoop.Prepare(rig.Repo, Key, "files");
        var input = File.ReadAllText(paths.Input);
        Assert.Contains("These guard tests pass on today's code and must keep passing (D477)", input);
        Assert.Contains($"- `{guardTest}` in `{guardFile}`: an order of 5 still goes through without approval", input);
        Assert.Contains(prepared["next"]!["limits"]!["disallowedTools"]!.AsArray().Select(x => (string)x!), l => l.EndsWith(guardFile + ")", StringComparison.Ordinal));

        // Slice 1 makes its test pass but breaks the guard: check 4 fails and names it.
        File.WriteAllText(Path.Combine(paths.Worktree, Service), File.ReadAllText(Path.Combine(paths.Worktree, Service)).Replace("total > ApprovalLimit * 10", "total > ApprovalLimit"));
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((WaitsTest, "Passed", null, null)));
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((guardTest, "Failed", "Assert.False() Failure", $"   at x in /ci/{guardFile}:line 7")));
        rig.Rebuilt = (_, _) => Task.FromResult<CodeGraph?>(FeatureGraph());
        Directory.CreateDirectory(paths.Work);
        File.WriteAllText(paths.Output, Rig.Plan().ToJsonString());
        var retry = await FixLoop.CheckAsync(rig.Repo, Key, Rig.Claude(), rig.Runner, (r, ct) => rig.Rebuilt(r, ct), TestContext.Current.CancellationToken);
        Assert.Equal("retry", (string)retry["status"]!);
        var tests = FixLoop.Load(paths)!["checks"]!.AsArray().Last(c => (string?)c!["name"] == "tests")!;
        Assert.Equal("failed", (string)tests["result"]!);
        Assert.Contains($"the guard `{guardTest}` failed-on-assertion", (string)tests["summary"]!);
        Assert.Contains("must keep passing: an order of 5 still goes through without approval, D477", (string)tests["summary"]!);

        // The guard passing again, slice 1 is done.
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((WaitsTest, "Passed", null, null)));
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((guardTest, "Passed", null, null)));
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((ReceiptTest, "Failed", "Assert.Equal() Failure", $"   at x in /ci/{FeatureFile}:line 9")));   // slice 2's, before its fixer
        rig.Runner.All = TestReportTests.Trx((WaitsTest, "Passed", null, null), (guardTest, "Passed", null, null), (ReceiptTest, "Failed", "later slice", ""));
        File.WriteAllText(paths.Output, Rig.Plan().ToJsonString());
        var one = await FixLoop.CheckAsync(rig.Repo, Key, Rig.Claude(), rig.Runner, (r, ct) => rig.Rebuilt(r, ct), TestContext.Current.CancellationToken);
        Assert.Equal("slice-done", (string)one["status"]!);
        if (Directory.Exists(paths.Worktree)) rig.Git("worktree", "remove", "--force", paths.Worktree);
    }

    [Fact]
    public async Task D426_an_edited_acceptance_test_fails_check_2_and_a_slice_test_still_failing_fails_check_4()
    {
        using var rig = new Rig(reproduce: false);
        ApprovedFeature(rig);
        // Slices of other tests than the approved ones are refused (written and approved again, slices not rebuilt).
        var slicesFile = Stangent.Tickets.Feature.FeatureSlices.File(new TicketPaths(rig.Root, Key));
        var good = File.ReadAllText(slicesFile);
        var stale = JsonNode.Parse(good)!.AsObject();
        stale["testsHash"] = "stale";
        File.WriteAllText(slicesFile, stale.ToJsonString());
        Assert.Equal("stale_slices", Assert.Throws<StangentException>(() => FixLoop.StartFeature(rig.Repo, Key, null, false)).Code);
        File.WriteAllText(slicesFile, good);
        FixLoop.StartFeature(rig.Repo, Key, null, false);
        var paths = new FixPaths(rig.Root, Key, feature: true);
        FixLoop.Prepare(rig.Repo, Key, "files");
        File.AppendAllText(Path.Combine(paths.Worktree, FeatureFile), "\n// loosened\n");
        File.WriteAllText(Path.Combine(paths.Worktree, Service), File.ReadAllText(Path.Combine(paths.Worktree, Service)).Replace("total > ApprovalLimit * 10", "total > ApprovalLimit"));
        Directory.CreateDirectory(paths.Work);
        File.WriteAllText(paths.Output, Rig.Plan().ToJsonString());
        var retry = await FixLoop.CheckAsync(rig.Repo, Key, Rig.Claude(), rig.Runner, (r, ct) => rig.Rebuilt(r, ct), TestContext.Current.CancellationToken);
        Assert.Equal("retry", (string)retry["status"]!);
        var files = FixLoop.Load(paths)!["checks"]!.AsArray().Last()!;
        Assert.Equal("files", (string)files["name"]!);
        Assert.Contains("frozen", (string)files["summary"]!);

        rig.WtGitIn(paths.Worktree, "checkout", "--", FeatureFile);
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((WaitsTest, "Failed", "Assert.True() Failure", $"   at x in /ci/{FeatureFile}:line 7")));
        File.WriteAllText(paths.Output, Rig.Plan().ToJsonString());
        var stopped = await FixLoop.CheckAsync(rig.Repo, Key, Rig.Claude(), rig.Runner, (r, ct) => rig.Rebuilt(r, ct), TestContext.Current.CancellationToken);
        Assert.Equal("check-failed", (string)stopped["stop"]!["reason"]!);
        Assert.Contains("this slice's test", (string)stopped["stop"]!["detail"]!);
        if (Directory.Exists(paths.Worktree)) rig.Git("worktree", "remove", "--force", paths.Worktree);
    }

    // ---- D442 (1), D446: the standards check after green ----

    const string Rule = "An order over the limit always goes through ApprovalQueue, never a bare flag on the order.";
    const string FixedLine = "return new Order(total, total > ApprovalLimit);";

    /// <summary>A committed rule file, as a team's AGENTS.md (D424).</summary>
    static void Rules(Rig rig)
    {
        File.WriteAllText(Path.Combine(rig.Root, "AGENTS.md"), $"# AGENTS.md\n\n- {Rule}\n");
        rig.Git("add", "AGENTS.md");
        rig.Git("commit", "-q", "-m", "rules");
    }

    static JsonObject Finding(string rule = Rule, string at = Service + ":14", string code = FixedLine) => new()
    {
        ["rule"] = rule, ["at"] = at, ["code"] = code, ["why"] = "The fix sets the flag on the order instead of queueing it.",
    };

    static JsonNode Reviewed(double usd = 0.05) => new JsonObject
    {
        ["type"] = "result", ["subtype"] = "success", ["num_turns"] = 3, ["rounds"] = 3, ["total_cost_usd"] = usd,
        ["stangent_run"] = new JsonObject { ["agent"] = FixLoop.Reviewer, ["model"] = "claude-sonnet-5-5", ["effort"] = "medium", ["mode"] = "agentic", ["claudeVersion"] = "9.9.9" },
    };

    /// <summary>The reviewer's call ended: its answer written where the step said, then <c>fix standards</c>.</summary>
    static JsonObject Review(Rig rig, JsonObject step, JsonObject? answer, double usd = 0.05)
    {
        Assert.Equal("review", (string?)step["next"]!["action"]);
        var output = Path.Combine(rig.Root, (string)step["next"]!["output"]!);
        if (answer is null) { if (File.Exists(output)) File.Delete(output); }
        else File.WriteAllText(output, answer.ToJsonString());
        return FixLoop.StandardsAsync(rig.Repo, Key, Reviewed(usd), rig.Runner, TestContext.Current.CancellationToken).GetAwaiter().GetResult();
    }

    static JsonObject Findings(params JsonObject[] f) => new() { ["findings"] = new JsonArray([.. f]) };

    [Fact]
    public void D446_a_rule_break_kept_by_code_fails_standards_and_goes_back_to_the_fixer_with_the_rule_and_the_line()
    {
        using var rig = new Rig();
        Rules(rig);
        rig.Start();
        rig.Prepare();
        rig.Fix();
        var step = rig.Check(Rig.Plan());
        // Every code check passed: the reviewer runs next, read-only in the worktree, inside the ticket's cap.
        Assert.Equal("review", (string?)step["status"]);
        Assert.Equal(FixLoop.Reviewer, (string?)step["next"]!["agent"]);
        var limits = step["next"]!["limits"]!;
        Assert.Equal("Read,Grep,Glob", (string?)limits["tools"]);
        Assert.Equal(rig.Wt, (string?)limits["cwd"]);
        Assert.Equal(0.3, (double)limits["maxBudgetUsd"]!);
        Assert.Contains($"Read({ClaudeRules.Absolute(rig.Wt)}/.stangent/**)", limits["disallowedTools"]!.AsArray().Select(t => (string)t!));
        var input = File.ReadAllText(Path.Combine(rig.Root, (string)step["next"]!["input"]!));
        Assert.Contains(Rule, input);                                  // the rule file
        Assert.Contains("+    14          " + FixedLine, input);       // the fixer's added line, numbered
        Assert.DoesNotContain("Orders_over_100_wait_for_approval", input);   // the proof's test is no part of the change
        Assert.Equal("review_due", Assert.Throws<StangentException>(() => rig.Check(Rig.Plan())).Code);

        // One finding code keeps, one it can't (a rule no file holds): the reviewer's one retry first, then the check.
        var retry = Review(rig, step, Findings(Finding(), Finding(rule: "Orders are always placed through the queue service.")));
        Assert.Equal("review-retry", (string?)retry["status"]);
        var retryInput = File.ReadAllText(Path.Combine(rig.Root, (string)retry["next"]!["input"]!));
        Assert.Contains("# Your previous attempt", retryInput);
        Assert.Contains("isn't quoted word for word from any rule file", retryInput);
        var back = Review(rig, retry, Findings(Finding(), Finding(rule: "Orders are always placed through the queue service.")));
        Assert.Equal("retry", (string?)back["status"]);
        Assert.Equal("run", (string?)back["next"]!["action"]);
        var standards = rig.State["checks"]!.AsArray().Last()!;
        Assert.Equal(("standards", "failed", 1), ((string)standards["name"]!, (string)standards["result"]!, (int)standards["round"]!));
        Assert.EndsWith("round-1-8-standards.txt", (string)standards["output"]!);   // D461: the second look is check 7 now
        var fixerInput = File.ReadAllText(rig.Paths.Input);
        Assert.Contains("- **standards**: 1 added line(s) break the repo's rules", fixerInput);
        Assert.Contains($"`{Service}:14` breaks the rule in AGENTS.md", fixerInput);
        Assert.Contains(Rule, fixerInput);
        Assert.Contains("the reviewer agent's judgment", fixerInput);
        Assert.Contains("Dropped by code's check", fixerInput);
        // The reviewer's calls count against the ticket's cap: the proof, the fixer, two reviews.
        Assert.Equal(0.4 + 0.5 + 0.05 + 0.05, (double)back["spentUsd"]!, 6);

        // The retry follows the rule: the check passes and the ticket is fixed.
        rig.Edit(Service, t => t.Replace(FixedLine, "return ApprovalQueue.Hold(new Order(total, total > ApprovalLimit));"));
        rig.Runner.Tests.Clear();
        var again = rig.Check(Rig.Plan(), Rig.Claude(usd: 0.3));
        var done = Review(rig, again, Findings());
        Assert.Equal("fixed", (string?)done["status"]);
        Assert.Equal("every check passed", (string?)rig.State["stop"]!["detail"]);
        Assert.Equal(("standards", "passed"), ((string)rig.State["checks"]!.AsArray().Last()!["name"]!, (string)rig.State["checks"]!.AsArray().Last()!["result"]!));
        Assert.Equal("fix: SHOP-1", rig.WtGit("log", "-1", "--format=%s").Trim());

        var run = FixLoop.Report(rig.Repo, Key);
        Assert.Empty(SchemaRegistry.Embedded.Validate(FixLoop.RunSchema, File.ReadAllText(rig.Paths.AgentRun)));
        Assert.Equal(3, run["steps"]!.AsArray().Count(x => (string)x!["name"]! == "reviewer"));
        Assert.Equal(0.4 + 0.5 + 0.3 + 0.15, (double)run["costUsd"]!, 6);
        var reviews = run["standards"]!.AsArray();
        Assert.Equal(["failed", "passed"], reviews.Select(r => (string)r!["result"]!));
        Assert.Equal($"{Service}:14", (string?)reviews[0]!["findings"]![0]!["at"]);
        Assert.Single(reviews[0]!["dropped"]!.AsArray());
        var report = File.ReadAllText(rig.Paths.Report);
        Assert.Contains("## Standards (D442)", report);
        Assert.Contains("the reviewer agent's judgment (`stangent-skill-reviewer`, an AI); code checked each finding it kept", report);
        Assert.Contains($"- **Round 1:** 1 rule break(s)\n  - `{Service}:14` breaks \"{Rule}\" (`AGENTS.md`)", report);
        Assert.Contains("- **Round 2:** no rule broken", report);
        Assert.Contains("3 reviewer call(s) for the standards check", report);
    }

    [Fact]
    public void D446_a_new_file_the_fixer_adds_is_part_of_the_change_the_reviewer_reads()
    {
        using var rig = new Rig();
        Rules(rig);
        rig.Start();
        rig.Prepare();
        rig.Fix();
        rig.Edit("Shop.Core/ApprovalQueue.cs", _ => "namespace Shop.Core;\n\npublic static class ApprovalQueue { }\n");
        var plan = Rig.Plan();
        plan["changes"]!.AsArray().Add(Rig.Change("Shop.Core/ApprovalQueue.cs", point: null));
        var step = rig.Check(plan);
        Assert.Equal("review", (string?)step["status"]);
        var diff = Stangent.Tickets.Skills.SkillReview.ParseDiff(File.ReadAllText(Path.Combine(rig.Paths.Dir, "standards", "change.diff")));
        Assert.Equal(["Shop.Core/ApprovalQueue.cs", Service], diff.Select(f => f.Path).Order(StringComparer.Ordinal));
        Assert.Equal("public static class ApprovalQueue { }", diff.Single(f => f.Path == "Shop.Core/ApprovalQueue.cs").Added[3]);
        Assert.Equal(FixedLine, diff.Single(f => f.Path == Service).Added[14].Trim());
    }

    [Fact]
    public void D446_a_rule_break_still_there_after_the_retry_stops_the_ticket_with_no_extra_round()
    {
        using var rig = new Rig();
        Rules(rig);
        rig.Start();
        rig.Prepare();
        rig.Fix();
        Assert.Equal("retry", (string?)Review(rig, rig.Check(Rig.Plan()), Findings(Finding()))["status"]);
        rig.Runner.Tests.Clear();
        var stopped = Review(rig, rig.Check(Rig.Plan(), Rig.Claude(usd: 0.3)), Findings(Finding()));
        Assert.Equal("check-failed", (string?)stopped["stop"]!["reason"]);
        Assert.Equal(2, (int)rig.State["round"]!);
        Assert.Equal(2, rig.State["calls"]!.AsArray().Count);   // two fixer calls: the one retry, no round for standards alone
        Assert.StartsWith("the standards check failed after the retry: 1 added line(s) break the repo's rules", (string)stopped["stop"]!["detail"]!);
        Assert.StartsWith("wip: SHOP-1", rig.WtGit("log", "-1", "--format=%s").Trim());   // the green code stays on the branch
        FixLoop.Report(rig.Repo, Key);
        Assert.Contains("## Last failed check: standards (round 2)", File.ReadAllText(rig.Paths.Report));
    }

    [Fact]
    public void D446_a_reviewer_with_no_usable_answer_leaves_standards_not_checked_never_passed()
    {
        using var rig = new Rig("fix:\n  ticketUsd: 1.1\n");
        Rules(rig);
        rig.Start();
        rig.Prepare();
        rig.Fix();
        var step = rig.Check(Rig.Plan());
        Assert.Equal(0.2, (double)step["next"]!["limits"]!["maxBudgetUsd"]!, 6);   // what's left of the ticket's $1.10, under $0.30
        var retry = Review(rig, step, null);
        Assert.Equal("review-retry", (string?)retry["status"]);
        var done = Review(rig, retry, null);
        Assert.Equal("fixed", (string?)done["status"]);
        Assert.Contains("standards not checked: the reviewer gave no usable answer", (string)rig.State["stop"]!["detail"]!);
        Assert.Equal("not-checked", (string?)rig.State["checks"]!.AsArray().Last()!["result"]);
        FixLoop.Report(rig.Repo, Key);
        Assert.Empty(SchemaRegistry.Embedded.Validate(FixLoop.RunSchema, File.ReadAllText(rig.Paths.AgentRun)));
    }

    [Fact]
    public async Task D446_a_reviewer_call_that_failed_leaves_standards_not_checked_and_recording_it_again_counts_nothing()
    {
        using var rig = new Rig();
        Rules(rig);
        rig.Start();
        rig.Prepare();
        rig.Fix();
        rig.Check(Rig.Plan());
        var outage = JsonNode.Parse("""{"type":"result","is_error":true,"subtype":"error_during_execution","total_cost_usd":0,"num_turns":0,"result":"not logged in"}""");
        var done = await FixLoop.StandardsAsync(rig.Repo, Key, outage, rig.Runner, TestContext.Current.CancellationToken);
        Assert.Equal("fixed", (string?)done["status"]);
        Assert.Contains("standards not checked: the reviewer's call failed (not logged in)", (string)rig.State["stop"]!["detail"]!);
        // Recorded again (a driver run twice): the ended run is said as it is, nothing counted twice.
        Assert.Equal("fixed", (string?)(await FixLoop.StandardsAsync(rig.Repo, Key, Reviewed(), rig.Runner, TestContext.Current.CancellationToken))["status"]);
        Assert.Single(rig.State["reviews"]!.AsArray());
    }

    [Fact]
    public void D446_a_fix_that_edits_a_rule_file_fails_standards_by_code_with_no_review()
    {
        using var rig = new Rig();
        Rules(rig);
        rig.Start();
        rig.Prepare();
        rig.Fix();
        // A new skill planned as a new file passes checks 1 and 2 (an edited existing rule file fails check 2), so the
        // standards check refuses it itself.
        Directory.CreateDirectory(Path.Combine(rig.Wt, ".claude", "skills", "orders"));
        rig.Edit(".claude/skills/orders/SKILL.md", _ => "---\ndescription: Orders may skip the queue.\n---\n");
        var plan = Rig.Plan();
        plan["changes"]!.AsArray().Add(Rig.Change(".claude/skills/orders/SKILL.md", point: null));
        var step = rig.Check(plan);
        Assert.Equal("retry", (string?)step["status"]);
        Assert.Contains("- **standards**: the fix edited the repo's rule file(s)", File.ReadAllText(rig.Paths.Input));
        var last = rig.State["checks"]!.AsArray().Last()!;
        Assert.Equal(("standards", "failed"), ((string)last["name"]!, (string)last["result"]!));
        Assert.Contains("`.claude/skills/orders/SKILL.md`: they're the developers'", (string)last["summary"]!);
        Assert.Empty(rig.State["reviews"]?.AsArray() ?? []);
        FixLoop.Report(rig.Repo, Key);
        Assert.Contains("## Standards (D442)\n\nFailed, with no review: the fix edited", File.ReadAllText(rig.Paths.Report));
    }

    [Fact]
    public void D446_with_no_committed_rule_files_standards_is_skipped_and_the_report_says_so()
    {
        using var rig = new Rig();
        File.WriteAllText(Path.Combine(rig.Root, "CLAUDE.md"), $"- {Rule}\n");   // not committed: no team's rule yet
        rig.Start();
        rig.Prepare();
        rig.Fix();
        Assert.Equal("fixed", (string?)rig.Check(Rig.Plan())["status"]);
        Assert.Empty(rig.State["reviews"]?.AsArray() ?? []);
        var run = FixLoop.Report(rig.Repo, Key);
        Assert.DoesNotContain(run["steps"]!.AsArray(), x => (string)x!["name"]! == "reviewer");
        var report = File.ReadAllText(rig.Paths.Report);
        Assert.Contains("| 1 | standards | ➖ skipped | no committed rule files", report);
        Assert.Contains("## Standards (D442)\n\nNot run: no committed rule files", report);
    }

    [Fact]
    public async Task D446_each_feature_slice_is_checked_on_its_own_change_and_the_reviews_count_against_the_slices_cap()
    {
        using var rig = new Rig("fix:\n  ticketUsd: 0.75\n", reproduce: false);
        Rules(rig);
        ApprovedFeature(rig);
        FixLoop.StartFeature(rig.Repo, Key, null, false);
        var paths = new FixPaths(rig.Root, Key, feature: true);
        FixLoop.Prepare(rig.Repo, Key, "files");
        File.WriteAllText(Path.Combine(paths.Worktree, Service), File.ReadAllText(Path.Combine(paths.Worktree, Service)).Replace("total > ApprovalLimit * 10", "total > ApprovalLimit"));
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((WaitsTest, "Passed", null, null)));
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((ReceiptTest, "Failed", "Assert.Equal() Failure", $"   at x in /ci/{FeatureFile}:line 9")));
        rig.Runner.All = TestReportTests.Trx((WaitsTest, "Passed", null, null), (ReceiptTest, "Failed", "later slice", ""));
        rig.Rebuilt = (_, _) => Task.FromResult<CodeGraph?>(FeatureGraph());
        Directory.CreateDirectory(paths.Work);
        File.WriteAllText(paths.Output, Rig.Plan().ToJsonString());
        var one = await FixLoop.CheckAsync(rig.Repo, Key, Rig.Claude(), rig.Runner, (r, ct) => rig.Rebuilt(r, ct), TestContext.Current.CancellationToken);
        Assert.Equal("review", (string)one["status"]!);
        Assert.Equal(1, (int)one["slice"]!);
        Assert.Equal(0.25, (double)one["next"]!["limits"]!["maxBudgetUsd"]!, 6);   // the slice's $0.75 less the fixer's $0.50
        File.WriteAllText(Path.Combine(rig.Root, (string)one["next"]!["output"]!), Findings().ToJsonString());
        var sliceDone = await FixLoop.StandardsAsync(rig.Repo, Key, Reviewed(0.1), rig.Runner, TestContext.Current.CancellationToken);
        Assert.Equal("slice-done", (string)sliceDone["status"]!);
        Assert.StartsWith("feat: " + Key + " slice 1", rig.Git("-C", paths.Worktree, "log", "-1", "--format=%s").Trim());

        // Slice 2's review reads slice 2's change only: slice 1's line is committed and not added again.
        FixLoop.Prepare(rig.Repo, Key, "files");
        File.AppendAllText(Path.Combine(paths.Worktree, Service), "\n// the receipt reads the flag\n");
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((WaitsTest, "Passed", null, null)));
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((ReceiptTest, "Passed", null, null)));
        rig.Runner.All = TestReportTests.Trx((WaitsTest, "Passed", null, null), (ReceiptTest, "Passed", null, null));
        File.WriteAllText(paths.Output, Rig.Plan().ToJsonString());
        var two = await FixLoop.CheckAsync(rig.Repo, Key, Rig.Claude(), rig.Runner, (r, ct) => rig.Rebuilt(r, ct), TestContext.Current.CancellationToken);
        Assert.Equal("review", (string)two["status"]!);
        var diff = Stangent.Tickets.Skills.SkillReview.ParseDiff(File.ReadAllText(Path.Combine(paths.Dir, "standards", "change.diff")));
        Assert.Equal(["// the receipt reads the flag"], diff.SelectMany(f => f.Added.Values).Where(l => l.Length > 0));
        // Slice 2's own $0.75 starts after slice 1's fixer and review ($0.60): less its fixer's $0.50, $0.25 is left.
        // Had slice 1's review not been counted where slice 2 starts, $0.15 would be.
        Assert.Equal(0.25, (double)two["next"]!["limits"]!["maxBudgetUsd"]!, 6);
        File.WriteAllText(Path.Combine(rig.Root, (string)two["next"]!["output"]!), Findings().ToJsonString());
        var fixedRun = await FixLoop.StandardsAsync(rig.Repo, Key, Reviewed(0.1), rig.Runner, TestContext.Current.CancellationToken);
        Assert.Equal("fixed", (string)fixedRun["stop"]!["reason"]!);

        var run = FixLoop.Report(rig.Repo, Key);
        Assert.Empty(SchemaRegistry.Embedded.Validate(FixLoop.RunSchemaV2, File.ReadAllText(paths.AgentRun)));
        Assert.Equal([1, 2], run["standards"]!.AsArray().Select(r => (int)r!["slice"]!));
        Assert.Contains(FixLoop.Load(paths)!["checks"]!.AsArray(), c => ((string)c!["output"]!).EndsWith("slice-2-round-1-8-standards.txt", StringComparison.Ordinal));   // D461: the second look is check 7 now
        Assert.Contains("- **Slice 2, round 1:** no rule broken", File.ReadAllText(paths.Report));
        if (Directory.Exists(paths.Worktree)) rig.Git("worktree", "remove", "--force", paths.Worktree);
    }

    // ---- D461: the second look after green ----

    const string Limit = "Shop.Core|F:Shop.Core.OrderService.ApprovalLimit";
    const string ReceiptFor = "Shop.Core|M:Shop.Core.Receipts.For(Shop.Core.Order)";

    /// <summary>The bundle's value path on the fixture: the limit (line 7), <c>Place</c> (10–15, the fix's own lines) and the
    /// receipt that reads the order (20); the fix touches only <c>Place</c>, so the look asks about the other two.</summary>
    static void ValuePathIn(Rig rig)
    {
        var limit = new Node(Limit, NodeKind.Field, "OrderService.ApprovalLimit", "project:Shop.Core/Shop.Core.csproj", Service, 7, 7);
        var place = new Node(Place, NodeKind.Method, "OrderService.Place", "project:Shop.Core/Shop.Core.csproj", Service, 10, 15);
        var receipt = new Node(ReceiptFor, NodeKind.Method, "Receipts.For", "project:Shop.Core/Shop.Core.csproj", Service, 20, 20);
        var answer = new ValuePath.Answer([
            new ValuePath.Place("V1", limit, 0, "the data the starting point holds", null, null, []),
            new ValuePath.Place("V2", place, 1, "reads `OrderService.ApprovalLimit`", "V1", limit.Name, []),
            new ValuePath.Place("V3", receipt, 2, "`OrderService.Place` calls it with the value", "V2", place.Name, []),
        ], 0, 0, 0, 0, 0, ValuePath.MaxSteps, ValuePath.MaxPlaces);
        var file = Path.Combine(rig.Root, ".stangent", "tickets", Key, "bundle.json");
        var bundle = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        bundle["valuePath"] = ValuePath.ToJson(answer, [], []);
        File.WriteAllText(file, bundle.ToJsonString());
    }

    static JsonObject LookAnswer(params JsonObject[] places) => new() { ["places"] = new JsonArray([.. places]), ["changes"] = new JsonArray() };
    static JsonObject NotSame(string id, string line) => new() { ["place"] = id, ["answer"] = "not-same", ["why"] = "it doesn't compare the total with the limit", ["line"] = line };

    static async Task<JsonObject> Look(Rig rig, JsonObject answer, double usd = 0.05)
    {
        File.WriteAllText(Path.Combine(rig.Paths.Dir, "look", "output.json"), answer.ToJsonString());
        return await FixLoop.LookAsync(rig.Repo, Key, Rig.Claude(rounds: 4, usd: usd), rig.Runner, (r, ct) => rig.Rebuilt(r, ct), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task D461_after_green_the_fixer_looks_at_each_place_its_change_didnt_touch_and_code_checks_each_answer()
    {
        using var rig = new Rig();
        ValuePathIn(rig);
        rig.Start();
        rig.Prepare();
        rig.Fix();
        var step = rig.Check(Rig.Plan());
        Assert.Equal(("look", "look"), ((string)step["status"]!, (string)step["next"]!["action"]!));
        Assert.Equal(FixLoop.LookSchema, (string)step["next"]!["schema"]!);
        Assert.Equal(FixLoop.LookTurns, (int)step["next"]!["limits"]!["maxTurns"]!);
        var input = File.ReadAllText(Path.Combine(rig.Root, (string)step["next"]!["input"]!));
        Assert.Contains("take **a second\nlook** (D461)", input);
        Assert.Contains("| V1 `OrderService.ApprovalLimit` | `Shop.Core/OrderService.cs` lines 7–7 |", input);
        Assert.Contains("| V3 `Receipts.For` |", input);
        Assert.DoesNotContain("| V2 `OrderService.Place`", input);   // the fix's own lines: not asked
        Assert.Contains("total > ApprovalLimit", input);                 // the fixer's change, as a diff
        Assert.Contains("# The ticket: SHOP-1", input);                   // D465: what a change's reason may quote
        Assert.Contains(Expected, input);
        Assert.Contains($"# The failing test your fix turns green\n\n- `{TestName}` in `{TestFile}`", input);

        // V3 left out, and V1's line made up: refused, one retry with what's wrong.
        var retry = await Look(rig, LookAnswer(NotSame("V1", "public const decimal ApprovalLimit = 1000;")));
        Assert.Equal(("look-retry", "look"), ((string)retry["status"]!, (string)retry["next"]!["action"]!));
        var again = File.ReadAllText(Path.Combine(rig.Root, (string)retry["next"]!["input"]!));
        Assert.Contains("isn't in `OrderService.ApprovalLimit`'s lines", again);
        Assert.Contains("the place V3 `Receipts.For` isn't answered", again);

        // Both answered from the places' own code: passed, then standards (none here), and the fix is done.
        var done = await Look(rig, LookAnswer(NotSame("V1", "public const decimal ApprovalLimit = 100;"),
            NotSame("V3", "public string For(Order order) => order.NeedsApproval ? \"waiting for approval\" : $\"paid {order.Total}\";")));
        Assert.Equal("fixed", (string)done["stop"]!["reason"]!);
        var checks = rig.State["checks"]!.AsArray().Select(c => ((string)c!["name"]!, (string)c["result"]!)).ToList();
        Assert.Equal([("plan", "passed"), ("files", "passed"), ("style", "skipped"), ("build", "passed"), ("tests", "passed"), ("test-reach", "passed"), ("second-look", "passed"), ("standards", "skipped")], checks);
        var run = FixLoop.Report(rig.Repo, Key);
        Assert.Empty(SchemaRegistry.Embedded.Validate(FixLoop.RunSchema, File.ReadAllText(rig.Paths.AgentRun)));
        Assert.Equal(["not-same", "not-same"], run["looks"]![0]!["places"]!.AsArray().Select(p => (string)p!["answer"]!));
        Assert.Equal(2, run["steps"]!.AsArray().Count(x => (string)x!["name"]! == "look"));   // both calls count toward the cap
    }

    [Fact]
    public async Task D461_a_place_answered_fixed_must_have_changed_and_edits_that_fail_a_check_are_put_back()
    {
        using var rig = new Rig();
        ValuePathIn(rig);
        rig.Start();
        rig.Prepare();
        rig.Fix();
        Assert.Equal("look", (string)rig.Check(Rig.Plan())["status"]!);
        JsonObject Fixed(string id) => new() { ["place"] = id, ["answer"] = "fixed", ["why"] = "the same limit check, fixed the same way" };
        JsonObject LimitLine() => NotSame("V1", "public const decimal ApprovalLimit = 100;");

        // `fixed` with nothing changed there: refused.
        var retry = await Look(rig, LookAnswer(LimitLine(), Fixed("V3")));
        Assert.Equal("look-retry", (string)retry["status"]!);
        Assert.Contains("answered `fixed`, but `Receipts.For`'s lines (`Shop.Core/OrderService.cs` lines 20–20) are as they were", File.ReadAllText(Path.Combine(rig.Root, (string)retry["next"]!["input"]!)));

        // Changed now, but the build breaks: the look's edit is put back and the first fix stands.
        var fixedByFix = File.ReadAllText(Path.Combine(rig.Wt, Service));
        rig.Edit(Service, s => s.Replace("\"waiting for approval\"", "\"waiting for someone's approval\""));
        var answer = LookAnswer(LimitLine(), Fixed("V3"));
        answer["changes"] = new JsonArray(Rig.Change(Service, "Receipts.For"));
        rig.Runner.BuildFails = "Shop.Core/OrderService.cs(20,5): error CS1002: ; expected";
        var done = await Look(rig, answer);
        Assert.Equal("fixed", (string)done["stop"]!["reason"]!);
        Assert.Equal(fixedByFix, File.ReadAllText(Path.Combine(rig.Wt, Service)));
        var look = rig.State["checks"]!.AsArray().OfType<JsonObject>().Single(c => (string)c["name"]! == "second-look");
        Assert.Equal("not-checked", (string)look["result"]!);
        Assert.Contains("failed the build check", (string)look["summary"]!);
        Assert.Contains("put back, the first fix stands", (string)look["summary"]!);
        Assert.True((bool)rig.State["lookRuns"]![0]!["reverted"]!);
        Assert.Equal("fix: SHOP-1", rig.WtGit("log", "-1", "--format=%s").Trim());
        Assert.DoesNotContain("someone's", rig.WtGit("show", "HEAD:" + Service));
    }

    [Fact]
    public async Task D463_edits_that_fail_a_recheck_go_to_the_looks_retry_first_and_a_good_retry_keeps_them()
    {
        using var rig = new Rig();
        ValuePathIn(rig);
        rig.Start();
        rig.Prepare();
        rig.Fix();
        Assert.Equal("look", (string)rig.Check(Rig.Plan())["status"]!);
        var fixedPlan = File.ReadAllText(rig.Paths.Output);
        JsonObject Answer()
        {
            var a = LookAnswer(NotSame("V1", "public const decimal ApprovalLimit = 100;"),
                new JsonObject { ["place"] = "V3", ["answer"] = "fixed", ["why"] = "the receipt reads the same flag, worded the same way" });
            a["changes"] = new JsonArray(Rig.Change(Service, "Receipts.For"));
            return a;
        }
        rig.Edit(Service, s => s.Replace("\"waiting for approval\"", "\"waiting for someone's approval\""));

        // First try: its edit breaks the build. Not put back yet: the look's one retry, with the failure.
        rig.Runner.BuildFails = "Shop.Core/OrderService.cs(20,5): error CS1002: ; expected";
        var retry = await Look(rig, Answer());
        Assert.Equal("look-retry", (string)retry["status"]!);
        Assert.Contains("- **build**: your edits failed it", File.ReadAllText(Path.Combine(rig.Root, (string)retry["next"]!["input"]!)));
        Assert.Contains("someone's", File.ReadAllText(Path.Combine(rig.Wt, Service)));   // the edit stays for the retry
        Assert.Equal(fixedPlan, File.ReadAllText(rig.Paths.Output));                        // the fix's plan as it was
        Assert.Contains("list every file you've edited on this look, on either try, in `changes` again", File.ReadAllText(Path.Combine(rig.Root, (string)retry["next"]!["input"]!)));
        Assert.Equal(2, (int)rig.State["look"]!["attempt"]!);

        // The retry builds: the edit is kept, every check passed again, and it's committed with the fix.
        rig.Runner.BuildFails = null;
        rig.Runner.Tests.Enqueue(Rig.Pass());
        var done = await Look(rig, Answer());
        Assert.Equal("fixed", (string)done["stop"]!["reason"]!);
        var look = rig.State["checks"]!.AsArray().OfType<JsonObject>().Single(c => (string)c["name"]! == "second-look");
        Assert.Equal("passed", (string)look["result"]!);
        Assert.Contains("passed every check again", (string)look["summary"]!);
        Assert.Contains("someone's", rig.WtGit("show", "HEAD:" + Service));
        Assert.False((bool)rig.State["lookRuns"]![0]!["reverted"]!);
    }

    [Fact]
    public async Task D463_a_recheck_that_fails_again_on_the_retry_puts_the_edits_back()
    {
        using var rig = new Rig();
        ValuePathIn(rig);
        rig.Start();
        rig.Prepare();
        rig.Fix();
        Assert.Equal("look", (string)rig.Check(Rig.Plan())["status"]!);
        var fixedByFix = File.ReadAllText(Path.Combine(rig.Wt, Service));
        JsonObject Answer()
        {
            var a = LookAnswer(NotSame("V1", "public const decimal ApprovalLimit = 100;"),
                new JsonObject { ["place"] = "V3", ["answer"] = "fixed", ["why"] = "the receipt reads the same flag, worded the same way" });
            a["changes"] = new JsonArray(Rig.Change(Service, "Receipts.For"));
            return a;
        }
        rig.Edit(Service, s => s.Replace("\"waiting for approval\"", "\"waiting for someone's approval\""));
        rig.Runner.BuildFails = "Shop.Core/OrderService.cs(20,5): error CS1002: ; expected";
        Assert.Equal("look-retry", (string)(await Look(rig, Answer()))["status"]!);
        var done = await Look(rig, Answer());   // still breaks the build
        Assert.Equal("fixed", (string)done["stop"]!["reason"]!);
        Assert.Equal(fixedByFix, File.ReadAllText(Path.Combine(rig.Wt, Service)));
        Assert.True((bool)rig.State["lookRuns"]![0]!["reverted"]!);
    }

    [Fact]
    public void D461_the_look_skips_what_it_cant_ask_and_a_quoted_line_must_be_real_code()
    {
        var places = new List<JsonObject>
        {
            new() { ["id"] = "V1", ["name"] = "A.B", ["file"] = "a.cs", ["line"] = 3, ["endLine"] = 5, ["how"] = "x", ["leaves"] = new JsonArray() },
            new() { ["id"] = "V2", ["name"] = "Setting", ["file"] = null, ["line"] = 0, ["how"] = "x", ["leaves"] = new JsonArray() },
        };
        IReadOnlyList<string> Lines(JsonObject _) => ["    if (x == null) return;", "    Send(x);", "}"];
        JsonObject A(string id, string answer, string? line = null) => new() { ["place"] = id, ["answer"] = answer, ["why"] = "a reason that is long enough", ["line"] = line };
        Assert.Contains("places[0] (V1): the line \"}\" is too short", FixLoop.LookProblems(LookAnswer(A("V1", "not-same", "}"), A("V2", "not-same")), places, _ => false, Lines)[0]);
        Assert.Empty(FixLoop.LookProblems(LookAnswer(A("V1", "not-same", "if (x  ==  null) return;"), A("V2", "not-same")), places, _ => false, Lines));   // spacing aside; a setting needs no line
        Assert.Contains(FixLoop.LookProblems(LookAnswer(A("V1", "not-same"), A("V1", "fixed"), A("V9", "fixed")), places, _ => true, Lines),
            e => e.Contains("answered twice", StringComparison.Ordinal));
        Assert.Equal(["no answer: give `places`, one entry for every place in your input"], FixLoop.LookProblems(null, places, _ => false, Lines));
    }

    sealed class Runner : ICommandRunner
    {
        public List<string> Commands { get; } = [];
        public List<string> Cwds { get; } = [];
        public Queue<string> Tests { get; } = new();
        public string? All { get; set; }
        public string? BuildFails { get; set; }

        public Task<CommandResult> RunAsync(string command, string cwd, TimeSpan timeout, IReadOnlyDictionary<string, string>? env = null, CancellationToken ct = default)
        {
            Commands.Add(command);
            Cwds.Add(cwd);
            if (command.Contains("--list-tests", StringComparison.Ordinal))
                return Task.FromResult(new CommandResult(0, "The following Tests are available:\n    Orders_over_100_wait_for_approval\n", false, 5));
            if (command.StartsWith("dotnet build", StringComparison.Ordinal))
                return Task.FromResult(BuildFails is null ? new CommandResult(0, "Build succeeded.", false, 5) : new CommandResult(1, BuildFails, false, 5));
            if (command.StartsWith("dotnet test", StringComparison.Ordinal))
            {
                var report = Regex.Match(command, "LogFileName=([^']+)").Groups[1].Value;
                var content = command.Contains("FullyQualifiedName~", StringComparison.Ordinal) ? Tests.Dequeue() : All;
                if (content is not null) File.WriteAllText(report, content);
                return Task.FromResult(new CommandResult(1, "", false, 10));
            }
            return Task.FromResult(new CommandResult(0, "", false, 1));
        }

        public IRunningProcess Start(string command, string cwd, IReadOnlyDictionary<string, string>? env = null) => throw new NotSupportedException();
    }
}
