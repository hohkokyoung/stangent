using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Spec.Fsd;
using Stangent.Tickets.Ci;
using Stangent.Tickets.Proof;
using Stangent.Tickets.Review;

/// <summary><c>stangent ci …</c>: Phase 7, Stangent in CI (D576–D593, phases/7-cicd.md). Each command is one job's work and
/// runs the same on a laptop (D24): the YAML only calls it.</summary>
static class CiCommands
{
    public static void Add(RootCommand root)
    {
        var ci = new Command("ci", "Phase 7: Stangent's jobs in CI, the same on a laptop (D576–D593).");
        root.Subcommands.Add(ci);

        var baseOption = new Option<string?>("--base") { Description = "The branch the PR merges into (main, origin/main); needed unless --full." };
        var headOption = new Option<string?>("--head") { Description = "The PR's pushed head (default: HEAD)." };
        var prOption = new Option<int?>("--pr") { Description = "The GitHub PR, with --post." };
        var postOption = new Option<bool>("--post") { Description = "Post to the PR given by --pr (through `gh`; in CI, GITHUB_TOKEN)." };
        var commandOption = new Option<string?>("--test-command") { Description = "The command that runs the whole .NET suite (default: ci.testCommand in stangent.yaml, else `dotnet test`); the picked run adds --filter." };
        var fullOption = new Option<bool>("--full") { Description = "Run the whole suite, no pick: the merge run's job (D578, D580); --base is then unused." };
        var tests = new Command("tests", "The tests job of a PR push (D578, D579, D583, D586): builds the map of the base, picks the tests the change needs from where the branch left it, from the map alone when there's no coverage, and runs them with the project's test command and a filter (the full suite when the pick says so, or when Stangent can't pick). Failing tests exit 1 and, with --pr N --post, post one line on the PR, edited in place; a later pass edits it. With --full, the whole suite (after a merge). One summary line on the run's page. No AI, free.") { baseOption, headOption, prOption, postOption, commandOption, fullOption };
        tests.SetAction(p => Cli.Run(p, "ci tests", ctx =>
        {
            var repo = ctx.Repo;
            var full = p.GetValue(fullOption);
            var baseRef = p.GetValue(baseOption);
            if (!full && baseRef is null) throw new StangentException("usage", "Option '--base' is required (unless --full).", ExitCodes.Usage);
            var headArg = p.GetValue(headOption);
            var head = Git.Run(repo.Root, $"rev-parse --verify {headArg ?? "HEAD"}^{{commit}}")?.Trim()
                ?? throw new StangentException("not_found", $"No commit '{headArg ?? "HEAD"}' here.", ExitCodes.NotFound);
            // The PR is read before the tests only to post on it: a fork's PR, GitHub down or `gh` missing never stops a test
            // (D584 (4), fresh check). Nothing is posted then, and the result says why.
            (IGitHubApi, PrPost.Pull, string?)? post = null;
            string? notPosted = null;
            try { post = Posting(repo, p.GetValue(prOption), p.GetValue(postOption), head); }
            catch (StangentException e) when (e.Code != "usage") { notPosted = e.Message; Console.Error.WriteLine("stangent: not posting: " + e.Message); }
            var command = p.GetValue(commandOption) ?? repo.Config.Ci.TestCommand;
            var result = CiTests.Run(repo, head, new CiTests.Options(
                Pick: full ? CiTests.Full : () =>
                {
                    using var map = PrMap.Ensure(repo, baseRef!, PrCommands.BuildMap, Console.Error);
                    return TestPick.Run(repo.Root, map.Graph, TestCoverage.Load(repo.Root), baseRef!, headArg);   // no --head: the working tree
                },
                TestCommand: command, Runner: new ShellRunner(), RepoFilter: repo.Config.Tickets.TestFilter,
                Post: post, Log: line => Console.Error.WriteLine("stangent: " + line)));
            if (notPosted is not null) result["github"] = new JsonObject { ["comment"] = "not posted", ["why"] = notPosted };
            if ((bool)result["passed"]!) return result;
            throw new CheckFailed("tests_failed", (string)result["summary"]!, result);
        }));
        ci.Subcommands.Add(tests);

        var prepareBase = new Option<string>("--base") { Description = "The branch the PR merges into (main, origin/main).", Required = true };
        var preparePr = new Option<int?>("--pr") { Description = "The GitHub PR whose posted summary may hold AI sections to keep." };
        var prepareHead = new Option<string?>("--head") { Description = "The PR's pushed head, checked against GitHub's (default: HEAD)." };
        var prepare = new Command("prepare", "Before the review job's `pr-review-run.sh` (D581 (2), D591): builds the map of the base (the review reuses it), rebuilds each FSD's truth map against its fresh flows, and, with --pr, reads the AI sections Stangent's own summary on the PR keeps into .stangent/pr/kept.json, so a review of the same change spends nothing. Free.") { prepareBase, preparePr, prepareHead };
        prepare.SetAction(p => Cli.Run(p, "ci prepare", ctx =>
        {
            var repo = ctx.Repo;
            // D597: `none` is no total cap (D126). Unattended, every push could spend without limit: CI needs dollars.
            if (string.Equals(repo.Config.Review.MaxCost?.Trim(), "none", StringComparison.OrdinalIgnoreCase))
                throw new StangentException("usage", "review.maxCost is `none` (no total cap): CI runs AI only under a cap in dollars. Set review.maxCost to dollars (1 is the default the docs suggest), or leave it unset for the free review.", ExitCodes.Usage);
            using var map = PrMap.Ensure(repo, p.GetValue(prepareBase)!, PrCommands.BuildMap, Console.Error);
            var truth = TruthMaps(repo, map.Root);
            JsonObject? kept = null;
            if (p.GetValue(preparePr) is { } number)
            {
                var head = Git.Run(repo.Root, $"rev-parse --verify {p.GetValue(prepareHead) ?? "HEAD"}^{{commit}}")?.Trim() ?? "";
                var (api, pull, me) = Posting(repo, number, true, head)!.Value;
                kept = PrPost.Kept(api, pull, me);
            }
            PrKept.Save(repo.Root, kept);
            return new JsonObject
            {
                ["map"] = new JsonObject { ["commit"] = map.Graph.Commit, ["root"] = map.Root },
                ["truthMaps"] = truth,
                ["kept"] = kept is null ? null : new JsonObject { ["key"] = (string?)kept["key"], ["head"] = (string?)kept["head"] },
            };
        }));
        ci.Subcommands.Add(prepare);
        AddMain(ci);
    }

    static void AddMain(Command ci)
    {
        var baseOption = new Option<string>("--base") { Description = "The branch just merged into, as this checkout names it (default: main).", DefaultValueFactory = _ => "main" };
        var pushOption = new Option<bool>("--push") { Description = "Push the changed saved files to the branch stangent/saved and open or update its one PR, and post the open PRs' re-reviews (through `gh`; in CI, GITHUB_TOKEN with contents and pull-requests write). Without it nothing leaves the machine: what would change is listed." };
        var main = new Command("main", "The Stangent job after a merge (D588, D591–D593): rebuilds the saved files code makes from the base as it is now (graph, flows keeping \"tested by\" where its code didn't change, areas, each FSD's truth map and view, the inventory, and the check that the PM's answers on tests still name what the app has; only those the project has), and with --push puts what changed on one standing PR and reviews every open PR again, free, keeping their AI sections. Lists what needs a person and what went stale that CI doesn't pay to refresh. Exit 6 when a Stangent step failed; never for what it found. The full suite is `ci tests --full`.") { baseOption, pushOption };
        main.SetAction(p => Cli.Run(p, "ci main", ctx =>
        {
            var repo = ctx.Repo;
            var baseRef = p.GetValue(baseOption)!;
            var push = p.GetValue(pushOption);
            IGitHubApi? api = null;
            string? slug = null, me = null;
            if (push)
            {
                api = new RetryingGitHubApi(new GhApi(), log: line => Console.Error.WriteLine("stangent: " + line));
                slug = PrPost.Repo(repo.Root, Environment.GetEnvironmentVariable("GITHUB_REPOSITORY"));
                me = PrPost.Me(api);
            }
            var prefix = Git.Run(repo.Root, "rev-parse --show-prefix")?.Trim() ?? "";
            var result = CiMain.Run(repo, new CiMain.Options(new ShellRunner(), Self(), push, api, slug, PrOthers.BranchOf(baseRef) ?? baseRef,
                ReReview: api is null ? null : pull =>
                {
                    // D581 (2): free, the AI sections its own summary keeps used when the change is the same.
                    PrKept.Save(repo.Root, PrPost.Kept(api, pull, me));
                    var review = PrCommands.Review(repo, baseRef, pull.HeadSha, null,
                        () => PrOthers.FromGitHub(api, slug!, pull.Number, pull.BaseRef.Length > 0 ? pull.BaseRef : PrOthers.BranchOf(baseRef), prefix), freeOnly: true);
                    review["github"] = PrPost.Post(api, pull, review, prefix, me, repo.Root);
                    return review;
                },
                Log: line => Console.Error.WriteLine("stangent: " + line), Me: me));
            if ((bool)result["ok"]!) return result;
            throw new CheckFailed("stangent_failed", (string)result["summary"]!, result, CiTests.FaultExit);
        }));
        ci.Subcommands.Add(main);
    }

    /// <summary>How to run this same stangent from a shell: its own executable, or <c>dotnet &lt;its dll&gt;</c>.</summary>
    static string Self()
    {
        var exe = Environment.ProcessPath ?? "stangent";
        var dll = typeof(CiCommands).Assembly.Location;
        return Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase) && dll.Length > 0
            ? $"{CiTests.Quote(exe)} {CiTests.Quote(dll)}" : CiTests.Quote(exe);
    }

    /// <summary>The PR to post to, refused when it's a fork's (D555 (4)) or its head isn't <paramref name="head"/>.</summary>
    internal static (IGitHubApi Api, PrPost.Pull Pull, string? Me)? Posting(StangentRepo repo, int? number, bool post, string head)
    {
        if (post && number is null) throw new StangentException("usage", "--post needs --pr <n>: the PR to post to.", ExitCodes.Usage);
        if (number is not null && !post) throw new StangentException("usage", "--pr is for posting: add --post.", ExitCodes.Usage);
        if (!post) return null;
        if (number <= 0) throw new StangentException("usage", "--pr takes the PR's number.", ExitCodes.Usage);
        IGitHubApi api = new RetryingGitHubApi(new GhApi(), log: line => Console.Error.WriteLine("stangent: " + line));
        var pull = PrPost.Open(api, PrPost.Repo(repo.Root, Environment.GetEnvironmentVariable("GITHUB_REPOSITORY")), number!.Value);
        return (api, pull, PrPost.Me(api));
    }

    /// <summary>D591: each FSD's truth map rebuilt against the flows in <paramref name="flowsRoot"/>; a document whose rulings need
    /// a person is listed, never fatal.</summary>
    internal static JsonArray TruthMaps(StangentRepo repo, string flowsRoot)
    {
        var list = new JsonArray();
        var dir = Path.Combine(repo.Root, "specs", "fsd");
        if (!Directory.Exists(dir)) return list;
        foreach (var docDir in Directory.GetDirectories(dir).Order(StringComparer.Ordinal))
        {
            var doc = Path.GetFileName(docDir);
            if (!File.Exists(Rulings.PathFor(repo.Root, doc))) continue;
            try
            {
                var report = TruthMap.Check(repo, doc, out var ok, flowsRoot);
                list.Add(new JsonObject { ["doc"] = doc, ["ok"] = ok, ["counts"] = report["counts"]?.DeepClone(), ["problems"] = report["problems"]?.DeepClone() });
            }
            catch (StangentException e) { list.Add(new JsonObject { ["doc"] = doc, ["ok"] = false, ["why"] = e.Message }); }
        }
        return list;
    }
}
