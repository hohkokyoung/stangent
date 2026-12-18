using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Stangent.Core;

/// <summary><c>stangent.yaml</c>, at the root of a repo stangent works on.</summary>
public sealed class StangentConfig
{
    public int Version { get; set; } = 1;
    public StoreConfig Store { get; set; } = new();
    public AiConfig Ai { get; set; } = new();
    /// <summary>
    /// Code-graph link detectors to run (D17). Empty means every built-in detector; list names to
    /// run only those; <c>[none]</c> runs none.
    /// </summary>
    /// <summary>Per-detector settings, e.g. <c>publish-handle: { handlerInterfaces: [...] }</c>.</summary>
    public Dictionary<string, Dictionary<string, List<string>>> DetectorSettings { get; set; } = [];
    public AdaptersConfig Adapters { get; set; } = new();
    /// <summary>📜 "usually changes together" evidence from git history (D35–D42).</summary>
    public HistoryConfig History { get; set; } = new();
    /// <summary>Reference pages (Phase 2, D54–D55).</summary>
    public SpecConfig Spec { get; set; } = new();
    /// <summary>Imported FSDs (Phase 2b, D16): where the original files are archived.</summary>
    public FsdConfig Fsd { get; set; } = new();
    /// <summary>Tickets (Phase 3, D69–D82): Jira, or YouTrack (D642).</summary>
    public TicketsConfig Tickets { get; set; } = new();
    /// <summary>The fix loop (Phase 4, D343, D348): each fixer call's cap and the ticket's whole cap.</summary>
    public FixConfig Fix { get; set; } = new();
    /// <summary>Layer 4's developer page (D281, D282): what it shows. Always written (D381).</summary>
    public PagesConfig Pages { get; set; } = new();
    public FlowsConfig Flows { get; set; } = new();
    /// <summary>Phase 5 (D490 (1), D524): how the repo starts what its tests need, confirmed once by a developer (D73).</summary>
    public TestsConfig Tests { get; set; } = new();
    /// <summary>Phase 6, the PR review (D542 (2)): the AI standards check's cost cap for CI.</summary>
    public ReviewConfig Review { get; set; } = new();
    /// <summary>Phase 7 (D578, D587): how CI runs the project's tests.</summary>
    public CiConfig Ci { get; set; } = new();
    /// <summary>Phase 7b (D617, D622): how release branches are made, and the services a release names.</summary>
    public ReleaseConfig Release { get; set; } = new();
    /// <summary>G.1 (D686): the agents that build and run code.</summary>
    public AgentsConfig Agents { get; set; } = new();
    /// <summary>Settings from before D381 that a stangent.yaml still holds (<c>components:</c>, <c>detectors:</c>, <c>history.enabled</c>, …): read, ignored
    /// and named in a warning, since every feature is now on. Never written.</summary>
    [YamlIgnore] public List<string> RemovedSettings { get; } = [];

    public sealed class AgentsConfig
    {
        /// <summary>Environment variables the code reads in a way Stangent can't name (D686 (3)), passed to the agents that
        /// build and run code beside the ones it finds. A setting a person commits, not a switch.</summary>
        public List<string> Env { get; set; } = [];
    }

    public sealed class FixConfig
    {
        /// <summary>Each fixer call's cap (D348): 30 turns and $1, and never more than what's left of <see cref="TicketUsd"/>.</summary>
        public ProveBudgetConfig CallBudget { get; set; } = new();
        /// <summary>The ticket's whole cap (D348), the bug proof's cost included.</summary>
        public double TicketUsd { get; set; } = 3.0;
        /// <summary>Files a build needs that the repo doesn't commit, such as an SDK pin a benchmark writes over
        /// <c>global.json</c> (D351): changed in the checkout without making it dirty, copied into the worktree as they
        /// are, left out of every check, and never the fixer's to edit. Relative to the repo.</summary>
        public List<string> LocalFiles { get; set; } = [];
        /// <summary>D426: .NET test projects that test against the real endpoint and storage, beside any whose file name
        /// holds "Integration" (Sonarr's <c>NzbDrone.Integration.Test</c>). Kavita's <c>API.Tests</c> is listed here.</summary>
        public List<string> IntegrationProjects { get; set; } = [];
        /// <summary>D426: the test writer's cap, as the reproducer's (30 turns, $1).</summary>
        public ProveBudgetConfig TestBudget { get; set; } = new();
    }

    public sealed class ReviewConfig
    {
        /// <summary>D542 (2), D126: the cap in dollars for <c>pr review</c>'s AI standards check when <c>--max-cost</c> isn't
        /// given (a CI run), or <c>none</c> for each review call's own cap. Unset: the rules aren't checked by AI.</summary>
        public string? MaxCost { get; set; }
    }

    public sealed class CiConfig
    {
        /// <summary>The command that runs the project's whole .NET suite (D578): <c>dotnet test src/Sonarr.sln</c>. The picked run
        /// adds <c>--filter</c> to it (VSTest's syntax), joined with <c>tickets.testFilter</c> when set.</summary>
        public string TestCommand { get; set; } = "dotnet test";
    }

    public sealed class ReleaseConfig
    {
        /// <summary>D617: <c>shared</c>, one branch <c>release/&lt;date&gt;</c> cut from <see cref="Prod"/> and later an MR into
        /// each target; or <c>separate</c>, <c>release/&lt;target&gt;-&lt;date&gt;</c> cut from its own target, prod's copying the
        /// tested uat branch's commits.</summary>
        public string Branches { get; set; } = "shared";
        /// <summary>D617: the prod branch a shared release branch is cut from.</summary>
        public string Prod { get; set; } = "main";
        /// <summary>D816: the environments before prod, each with its branch (<c>dev: develop</c>); a commit is in one once its
        /// branch holds it. Prod's branch is <see cref="Prod"/>, never named here. A branch the repo doesn't have is left out.</summary>
        public Dictionary<string, string> Environments { get; set; } = new(StringComparer.Ordinal) { ["dev"] = "dev", ["uat"] = "uat" };
        /// <summary>D622: the deployable apps and the folders each builds from (relative to the repo). Empty: found by code, 🟡.</summary>
        public List<ServiceConfig> Services { get; set; } = [];
        /// <summary>D623, D637 (5): the checks on a merged commit that are the deploy (a reusable workflow's job may be named by its
        /// last part). Empty: every check except Stangent's own <c>release-status</c> job.</summary>
        public List<string> DeployChecks { get; set; } = [];
        /// <summary>D624, D654: the ticket tracker after a passed deploy (<c>release tickets</c>).</summary>
        public ReleaseTicketsConfig Tickets { get; set; } = new();
        /// <summary>D654: <c>release.jira</c>, the old name of <see cref="Tickets"/>: still read, never written by <c>init</c>. Where
        /// both name a target, <c>release.tickets</c> wins.</summary>
        [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
        public ReleaseTicketsConfig? Jira { get; set; }
        /// <summary>The status each target's released tickets move to: <c>release.jira.status</c>, then <c>release.tickets.status</c> over it.</summary>
        [YamlIgnore]
        public IReadOnlyDictionary<string, string> TicketStatus =>
            (Jira?.Status ?? []).Concat(Tickets.Status).GroupBy(kv => kv.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last().Value, StringComparer.Ordinal);
        /// <summary>Layer 5 (D126, D647 (2)): one release's cost cap for its AI steps (advice, words, rewrite), in dollars, or
        /// <c>none</c> for no total; <c>--max-cost</c> wins. Unset: no AI step runs and no rewrite is offered.</summary>
        public string? MaxCost { get; set; }
    }

    public sealed class ReleaseTicketsConfig
    {
        /// <summary>D624 (1): the status each target's released tickets move to, by target branch, in the team's own words
        /// (<c>uat: In UAT</c>, <c>main: Done</c>). A target missing here gets comments only.</summary>
        public Dictionary<string, string> Status { get; set; } = [];
    }

    public sealed class ServiceConfig
    {
        public string Name { get; set; } = "";
        public List<string> Folders { get; set; } = [];
    }

    public sealed class StoreConfig
    {
        public string Root { get; set; } = ".stangent/store";
    }

    public sealed class AiConfig
    {
        /// <summary>False turns off every AI step; only code-only parts run (D24).</summary>
        public bool Enabled { get; set; } = true;
        /// <summary>The model every AI step runs on, unless <see cref="Steps"/> names another (D161). Unset with no run flag: a run refuses.</summary>
        public string? Model { get; set; }
        /// <summary>Claude Code's effort level for every AI step: low, medium, high, xhigh or max (D161).</summary>
        public string? Effort { get; set; }
        /// <summary>Per-step settings by agent name (<c>stangent-fsd-reviewer</c>); either field may be left to the global one.</summary>
        public Dictionary<string, AiStepConfig> Steps { get; set; } = [];
    }

    public sealed class AiStepConfig
    {
        public string? Model { get; set; }
        public string? Effort { get; set; }
    }

    /// <summary>
    /// For each file, its last <see cref="Window"/> commits that survive the noise filters; a partner
    /// is 📜 when it changed in at least <see cref="MinShared"/> of them and <see cref="MinShare"/> of them (D35).
    /// </summary>
    public sealed class HistoryConfig
    {
        // Tuned on nopCommerce and Sonarr, then frozen before judging (D43; benchmark/results/2026-10-19-phase1c-tuning.json).
        public int Window { get; set; } = 10;
        public int MinShared { get; set; } = 3;
        public double MinShare { get; set; } = 0.2;
        /// <summary>Commits touching more files on the map than this are dropped (D37).</summary>
        public int MaxFiles { get; set; } = 50;
        /// <summary>Bot authors (name or email) beyond those ending in <c>[bot]</c> (D37).</summary>
        public List<string> BotAuthors { get; set; } = [];
        /// <summary>Join a moved file's old history to its current path (D38).</summary>
        public bool FollowRenames { get; set; } = true;
    }

    /// <summary>
    /// How a reference page's slice is cut (D54): the walk from its entry point, at most <see cref="Depth"/> lines deep
    /// (<see cref="BackendDepth"/> from an endpoint or handler). A bundle bigger than <see cref="MaxBundleChars"/> is
    /// reported, never cut (Phase 2 plan, step 2).
    /// </summary>
    public sealed class SpecConfig
    {
        public int Depth { get; set; } = 6;
        public int BackendDepth { get; set; } = 4;
        /// <summary>Screens stop at the endpoints they call, and every endpoint gets its own page.</summary>
        public bool SplitAtEndpoints { get; set; } = true;
        /// <summary>A point with this many distinct callers or more is included but not walked into (0: off).</summary>
        public int HubCallers { get; set; } = 10;
        public int MaxBundleChars { get; set; } = 260_000;
    }

    /// <summary>
    /// Layer 4's developer page (D281, D282). Both are judgements fitted to three repos, not measured limits, hence settings.
    /// </summary>
    public sealed class PagesConfig
    {
        /// <summary>D281: a change more than this percent of the app's start flows pass through (and at least 10 flows) is a framework
        /// change: listed under "Changes made in shared code", not drawn, and it doesn't make a click a changing one. 1–100.</summary>
        public int FrameworkShare { get; set; } = 10;
        /// <summary>D282, D286: a click's chart with more nodes than this isn't drawn; the page says how many it would have had. At least 1.</summary>
        public int ChartCap { get; set; } = 60;
    }

    /// <summary>Layer 3's flows (D302).</summary>
    public sealed class FlowsConfig
    {
        /// <summary>D302: namespaces of outside services' client libraries beyond the defaults (a name and everything under it, or a
        /// namespace and type such as <c>Acme.Billing.Client</c>): a call into one is an outside call, not a package call.</summary>
        public List<string> OutsideLibraries { get; set; } = [];
    }

    public sealed class FsdConfig
    {
        public ArchiveConfig? Archive { get; set; }
        /// <summary>The areas the FSD covers: routes or route prefixes (<c>/settings</c> covers <c>/settings/tags</c>).
        /// Empty: every screen. Screens outside it are never listed as undocumented.</summary>
        public List<string> Scope { get; set; } = [];
        /// <summary><c>fsd export</c>: a chapter longer than this many lines is cut at its next heading level (D122). <c>--max-lines</c> overrides it.</summary>
        public int ExportMaxLines { get; set; } = 1500;
        /// <summary><c>fsd review</c>'s cap per run (D341): turns and dollars, its one retry inside it. D321 used 105K tokens, Kavita 205–242K.</summary>
        public ReviewBudgetConfig ReviewBudget { get; set; } = new();
        /// <summary><c>fsd sentence</c>'s cap per sentence (D802): turns and dollars, its one retry inside it. The first trial's dearest sentence took $0.10 and 14 turns (D806).</summary>
        public SentenceBudgetConfig SentenceBudget { get; set; } = new();
        /// <summary>How many sentences of one section <c>fsd sentences</c> puts in one call at most (D806). 1 asks them one at a time.</summary>
        public int SentencesPerCall { get; set; } = 10;
        /// <summary>How many review runs <c>fsd review-merge</c> unions (D341, D324: two merged found 28–29 of 30).</summary>
        public int ReviewRuns { get; set; } = 2;
        /// <summary>An attachment holding more text than this is marked "not checked" in the import report and its record (D123). A stated setting, not a measured one.</summary>
        public int AttachmentChars { get; set; } = 40000;
        public ExcelConfig Excel { get; set; } = new();
    }

    /// <summary>When a workbook is flagged as very large in the import report (D123). It's still imported; these only say when to look. Stated settings, not measured ones.</summary>
    public sealed class ExcelConfig
    {
        public int LargeSheets { get; set; } = 50;
        public int LargeRows { get; set; } = 100000;
    }

    /// <summary>
    /// Where original documents go (D16): a folder outside the repo, or a second git repo (<see cref="Git"/>: each
    /// original is committed there). Citations name the archive by <see cref="Name"/>, so moving it changes one setting.
    /// </summary>
    public sealed class ArchiveConfig
    {
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
        public bool Git { get; set; }
    }

    /// <summary>
    /// Phase 3's settings (names are plan details, D73–D82). <see cref="Site"/> is what Jira calls the site
    /// (<c>acme.atlassian.net</c>, or its cloudId), or YouTrack's address (<c>acme.youtrack.cloud</c>, D642). <see cref="Fields"/> maps a bug's parts (<c>steps</c>, <c>expected</c>,
    /// <c>actual</c>, <c>version</c>, <c>environment</c>) to the Jira field that holds them, by its label.
    /// </summary>
    public sealed class TicketsConfig
    {
        public string? Site { get; set; }
        /// <summary>Atlassian's MCP server (D82).</summary>
        public string Endpoint { get; set; } = "https://mcp.atlassian.com/v2/mcp";
        /// <summary><c>oauth</c> (a person's browser sign-in, the default) or <c>apiToken</c> (unattended runs, D73).</summary>
        public string Auth { get; set; } = "oauth";
        /// <summary>The account's email, for <c>apiToken</c>.</summary>
        public string? Email { get; set; }
        /// <summary>The tracker's project keys Stangent may read and post in; a new ticket (D796) goes in the first.</summary>
        public List<string> Projects { get; set; } = [];
        /// <summary>Issue types that are bugs (D75).</summary>
        public List<string> BugTypes { get; set; } = ["Bug"];
        public Dictionary<string, string> Fields { get; set; } = [];
        /// <summary>The default tone of a draft comment: <c>internal</c> or <c>client</c> (D74).</summary>
        public string Tone { get; set; } = "internal";
        /// <summary>The bundle's size cap in characters (D71).</summary>
        public int BundleChars { get; set; } = 40_000;
        /// <summary>How much of one text attachment goes into the bundle (D72); the rest is a pointer to the file.</summary>
        public int AttachmentChars { get; set; } = 8_000;
        /// <summary>A folder of saved MCP results (<c>&lt;KEY&gt;/raw</c>, <c>&lt;KEY&gt;/attachments</c>): tickets are read from it
        /// instead of Jira, so a score replays exactly what was read (D77). Relative to the repo.</summary>
        public string? Replay { get; set; }
        /// <summary>How to build, start and seed the app for Playwright reproductions (D76). None: unit proof only.</summary>
        public AppConfig? App { get; set; }
        /// <summary>Extra arguments for every <c>dotnet build</c> and <c>dotnet test</c> the bug proof runs (a repo that builds
        /// only from its solution, e.g. <c>-p:SolutionDir={root}/src/</c>); <c>{root}</c> is the repo's folder.</summary>
        public string DotnetArgs { get; set; } = "";
        /// <summary>The repo's own unit-test filter, for runs of a whole test project (the baseline and --verify): leaves out
        /// tests that need a network, a database or a person.</summary>
        public string? TestFilter { get; set; }
        /// <summary>The cap per reproduction attempt (D81).</summary>
        public ProveBudgetConfig ProveBudget { get; set; } = new();
        /// <summary>The file finder's cap per call (D101): turns and dollars; its one retry gets the same again.</summary>
        public ProveBudgetConfig FindBudget { get; set; } = new();
        /// <summary>The project's own files of UI texts for the page index (D87): a string in the code that is a key in one of
        /// them (<c>translate('Key')</c>, <c>t("a.b")</c>, <c>Label = "Key"</c>) is indexed with its text. JSON (nested keys
        /// joined with dots) or <c>.resx</c>, relative to the repo, e.g. <c>src/NzbDrone.Core/Localization/Core/en.json</c>.</summary>
        public List<string> TextFiles { get; set; } = [];
        /// <summary>The page ranking's weights (D87), tuned on Sonarr and checked on Bitwarden; a repo may tune its own.
        /// Unset values keep the defaults.</summary>
        public RankConfig Rank { get; set; } = new();

        /// <summary>D642: YouTrack's field names, read when <c>adapters.tickets</c> is <c>youtrack</c>.</summary>
        public YouTrackConfig Youtrack { get; set; } = new();

        public bool IsBugType(string type) => BugTypes.Any(t => string.Equals(t, type, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>D642: which YouTrack custom fields hold a ticket's status, type, priority and affected versions.</summary>
    public sealed class YouTrackConfig
    {
        public string StateField { get; set; } = "State";
        public string TypeField { get; set; } = "Type";
        public string PriorityField { get; set; } = "Priority";
        public string VersionsField { get; set; } = "Affected versions";
    }

    public sealed class AppConfig
    {
        public string? Build { get; set; }
        public string? Start { get; set; }
        public string? Seed { get; set; }
        public string? Url { get; set; }
        public int ReadySeconds { get; set; } = 120;
        /// <summary>Where new Playwright reproduction specs go, relative to the repo (D76).</summary>
        public string SpecDir { get; set; } = "e2e/stangent";
        /// <summary>Where Playwright runs from (its package.json and config), relative to the repo; null: the repo root.</summary>
        public string? PlaywrightDir { get; set; }
    }

    public sealed class RankConfig
    {
        public double? DepthDecay { get; set; }
        public double? PhraseBoost { get; set; }
        public double? WinnerRatio { get; set; }
        public double? SummaryWeight { get; set; }
        public double? LengthNorm { get; set; }
    }

    /// <summary><c>fsd.reviewBudget</c> (D341): its own defaults, so setting only one value keeps the other's.</summary>
    public sealed class ReviewBudgetConfig
    {
        public double Usd { get; set; } = 3.0;
        public int Turns { get; set; } = 60;
    }

    /// <summary><c>fsd.sentenceBudget</c> (D802): its own defaults, so setting only one value keeps the other's.</summary>
    public sealed class SentenceBudgetConfig
    {
        public double Usd { get; set; } = 0.3;
        public int Turns { get; set; } = 30;
    }

    public sealed class TestsConfig
    {
        /// <summary>D490 (1): the repo's own way of starting the services its tests need (a compose file, an Aspire AppHost, a test
        /// base class); null when the tests need none. Layer 7's writer is told to use it (D525).</summary>
        public string? Services { get; set; }
    }

    public sealed class ProveBudgetConfig
    {
        public double Usd { get; set; } = 1.0;
        public int Turns { get; set; } = 30;
    }

    /// <summary>Reserved in Phase 0; each adapter is built by the phase that first needs it (D24).</summary>
    public sealed class AdaptersConfig
    {
        public string? Tickets { get; set; }
        public string? CodeHost { get; set; }
        public string? Ci { get; set; }
        public string? Archive { get; set; }
    }
}

/// <summary>A repo stangent has been initialised in, and where its files live.</summary>
public sealed class StangentRepo
{
    /// <summary>A name or branch in settings that git and a shell take as one word: no space, no leading dash.</summary>
    static readonly System.Text.RegularExpressions.Regex SafeName = new(@"^[A-Za-z0-9_.][A-Za-z0-9_./-]*$");

    public const string ConfigFile = "stangent.yaml";

    /// <summary>Lines <c>stangent init</c> adds to the repo's .gitignore (D690): everything under <c>.stangent/</c> is run or
    /// derived data, never committed (D7, D21, D52), except the store (D8), let back in on purpose. A folder added later is
    /// ignored the day it appears, with nothing to remember.</summary>
    public IReadOnlyList<string> GitIgnoreLines => GitIgnore.LinesFor(Root, StoreRoot);

    static readonly IDeserializer Reader = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .Build();

    static readonly ISerializer Writer = new SerializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .Build();

    StangentRepo(string root, StangentConfig config)
    {
        Root = root;
        Config = config;
    }

    public string Root { get; }
    public StangentConfig Config { get; }
    public string StoreRoot => Path.GetFullPath(Path.Combine(Root, Config.Store.Root));
    public string IndexPath => Path.Combine(Root, ".stangent", "index.sqlite");
    public string TelemetryDir => Path.Combine(Root, ".stangent", "telemetry");

    /// <summary>Identifies the repo in telemetry without revealing its path.</summary>
    public string Id => CanonicalJson.Hash(Root)[..16];

    /// <summary>Finds the nearest <c>stangent.yaml</c> at or above <paramref name="startDir"/>.</summary>
    public static StangentRepo Discover(string startDir) =>
        TryDiscover(startDir) ?? throw new StangentException("not_initialised",
            $"No {ConfigFile} at or above {startDir}. Run `stangent init` first.", ExitCodes.Usage);

    public static StangentRepo? TryDiscover(string startDir)
    {
        for (var dir = new DirectoryInfo(Path.GetFullPath(startDir)); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, ConfigFile);
            if (File.Exists(path)) return new StangentRepo(dir.FullName, Load(path));
        }
        return null;
    }

    /// <summary>
    /// Writes a default <c>stangent.yaml</c> (never overwrites one), creates the store folder and
    /// adds the git-ignore lines. Safe to run twice.
    /// </summary>
    public static (StangentRepo Repo, bool Created) Init(string dir)
    {
        var root = Path.GetFullPath(dir);
        if (!Directory.Exists(root))
            throw new StangentException("not_found", $"Directory {root} does not exist.", ExitCodes.NotFound);

        var configPath = Path.Combine(root, ConfigFile);
        var created = !File.Exists(configPath);
        if (created) File.WriteAllText(configPath, Writer.Serialize(new StangentConfig()));

        var repo = new StangentRepo(root, Load(configPath));
        Directory.CreateDirectory(repo.StoreRoot);
        GitIgnore.Add(Path.Combine(root, ".gitignore"), repo.GitIgnoreLines);
        return (repo, created);
    }

    static StangentConfig Load(string path)
    {
        try
        {
            var (text, removed) = RemovedSettingsOf(File.ReadAllText(path));
            var config = Reader.Deserialize<StangentConfig?>(text) ?? new StangentConfig();
            config.RemovedSettings.AddRange(removed);
            if (config.Pages.FrameworkShare is < 1 or > 100)
                throw new StangentException("invalid_config", $"{path}: pages.frameworkShare is {config.Pages.FrameworkShare}; it is a percent of the app's flows, 1 to 100.");
            if (config.Pages.ChartCap < 1)
                throw new StangentException("invalid_config", $"{path}: pages.chartCap is {config.Pages.ChartCap}; it is a number of chart nodes, at least 1.");
            foreach (var lib in config.Flows.OutsideLibraries)
                if (string.IsNullOrWhiteSpace(lib) || !System.Text.RegularExpressions.Regex.IsMatch(lib, @"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$"))
                    throw new StangentException("invalid_config", $"{path}: flows.outsideLibraries has '{lib}'; each entry is a namespace (or namespace and type), such as Acme.Billing.");
            foreach (var (env, branch) in config.Release.Environments)
            {
                if (env == "prod")
                    throw new StangentException("invalid_config", $"{path}: release.environments names prod; prod's branch is release.prod (D816).");
                if (!SafeName.IsMatch(env) || !SafeName.IsMatch(branch ?? ""))
                    throw new StangentException("invalid_config", $"{path}: release.environments has '{env}: {branch}'; each is a name and a branch, such as uat: uat.");
            }
            if (config.Release.Branches is not ("shared" or "separate"))
                throw new StangentException("invalid_config", $"{path}: release.branches is '{config.Release.Branches}'; it is shared or separate (D617).");
            if (config.Version != 1)
                throw new StangentException("unsupported_config", $"{path}: version {config.Version} is not supported (expected 1).");
            return config;
        }
        catch (YamlException e)
        {
            // A setting cut with the old link route (D342) says so, rather than only that YAML didn't know it.
            var cut = CutKeys.FirstOrDefault(k => e.Message.Contains($"Property '{k}' not found", StringComparison.Ordinal));
            throw new StangentException("invalid_config", cut is null ? $"{path}: {e.Message}" : $"{path}: {e.Message} `{cut}` was cut with the old link route (D342); take it out of stangent.yaml.");
        }
    }

    /// <summary>Switches removed by D381 (D388): a key path, top level or one level down. <c>ai.enabled</c> stays: it is a client's
    /// "no external AI" rule (D24), not a component switch.</summary>
    public static readonly string[] RemovedKeys =
        ["components", "detectors", "history.enabled", "fsd.findings", "fsd.attachmentHome", "fsd.compareTables", "tickets.aiPoints"];

    /// <summary>Takes the removed keys out of the YAML, so a stangent.yaml written before D381 still loads, and names those it held.</summary>
    internal static (string Text, List<string> Removed) RemovedSettingsOf(string text)
    {
        var stream = new YamlDotNet.RepresentationModel.YamlStream();
        try { stream.Load(new StringReader(text)); }
        catch (YamlException) { return (text, []); } // the deserializer reports it with its line
        if (stream.Documents.Count == 0 || stream.Documents[0].RootNode is not YamlDotNet.RepresentationModel.YamlMappingNode root) return (text, []);
        var removed = new List<string>();
        foreach (var key in RemovedKeys)
        {
            var parts = key.Split('.');
            var map = root;
            if (parts.Length == 2)
            {
                if (!map.Children.TryGetValue(new YamlDotNet.RepresentationModel.YamlScalarNode(parts[0]), out var inner) || inner is not YamlDotNet.RepresentationModel.YamlMappingNode m) continue;
                map = m;
            }
            if (map.Children.Remove(new YamlDotNet.RepresentationModel.YamlScalarNode(parts[^1]))) removed.Add(key);
        }
        if (removed.Count == 0) return (text, removed);
        var w = new StringWriter();
        stream.Save(w, assignAnchors: false);
        return (w.ToString(), removed);
    }

    /// <summary>The <c>fsd:</c> and <c>spec:</c> settings D342 cut, named in the error a stangent.yaml still holding one gets.</summary>
    static readonly string[] CutKeys = ["disprove", "skipApproval", "attachmentsInChecks", "judgeFinerVerdicts", "groupSections", "groupMaxChars", "ask", "askMaxPages"];
}

/// <summary>The gate every AI step calls first (D24).</summary>
public static class AiPolicy
{
    public static void EnsureAllowed(StangentConfig config, string step)
    {
        if (!config.Ai.Enabled)
            throw new StangentException("ai_disabled",
                $"AI is switched off for this repo (ai.enabled: false), so '{step}' can't run.", ExitCodes.AiDisabled);
    }
}
