using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Tickets.Fix;

namespace Stangent.Tickets.Skills;

/// <summary>
/// D424 (2), (5), D429 (6), D432: online skill packs, from an allow-list pinned to a commit, copied into the repo and never
/// fetched at run time. Code flags any text that tells an agent to run a command, fetch a URL or touch a secret, for a
/// developer to read before committing (the commit is the confirmation, D424 (3)). The three design packs go into one
/// skill, <c>.claude/skills/ui-design/</c>: a conductor <c>SKILL.md</c> and the packs unchanged in <c>before/</c>,
/// <c>during/</c>, <c>after/</c>.
/// </summary>
public static partial class SkillPacks
{
    /// <summary>One allow-listed pack: where it is, pinned, and why it's there.</summary>
    /// <param name="Stage">before, during or after for a design pack (into <c>ui-design/</c>); "" for a stack pack (its own folder).</param>
    /// <param name="Stack">The stack or area a pack is for (<see cref="Detect"/>); null for the design packs.</param>
    public sealed record Pack(string Id, string Name, string Repo, string Commit, string Path, string License, string Stage, string Why, string? Stack = null);

    /// <summary>
    /// The allow-list. A pack is added by a person, with its commit, licence and reason, and moved to a newer commit only by
    /// editing this list (the developer then runs <c>skills add</c> again and reads the diff).
    /// </summary>
    public static readonly Pack[] AllowList =
    [
        new("ui-ux-pro-max", "UI UX Pro Max", "https://github.com/nextlevelbuilder/ui-ux-pro-max-skill", "2de1134dc4d1cfe112934611ae5803ae17a1bd7e",
            ".claude/skills/ui-ux-pro-max", "MIT", "before",
            "the design-system and research stage: style, palette, typography, UX rules (D424 (5))"),
        new("frontend-design", "frontend-design", "https://github.com/anthropics/claude-plugins-official", "d7d32797e7e02708d0bb00ffe8b8f2397dc1aea6",
            "plugins/frontend-design/skills/frontend-design", "Apache-2.0", "during",
            "Anthropic's published skill: visual direction while building the interface (D424 (5))"),
        new("impeccable", "impeccable", "https://github.com/pbakaus/impeccable", "b49177d32788f2dc585c42831d845dacf1ebed2c",
            ".claude/skills/impeccable", "Apache-2.0", "after",
            "critique, accessibility audit and polish against DESIGN.md (D424 (5))"),
        // D433: stack packs, by the bar "reputable and many voted" (D424 (2)): the framework's own team where it publishes one.
        new("dotnet-webapi", "dotnet-webapi (Microsoft)", "https://github.com/dotnet/skills", "c227688ed14de4467e3e45f95dc69a94e905e219",
            "plugins/dotnet-aspnetcore/skills/dotnet-webapi", "MIT", "",
            "Microsoft's own .NET skills repo: ASP.NET Core Web API endpoints, HTTP semantics, OpenAPI, error handling", "aspnetcore"),
        new("react-best-practices", "react-best-practices (Vercel)", "https://github.com/vercel-labs/agent-skills", "1a2c79d4e6c4a2283dc2c614b6538cbe1ed5ca62",
            "skills/react-best-practices", "MIT", "",
            "Vercel Engineering's React performance rules, the most-starred skills repo for React", "react"),
        new("angular-developer", "angular-developer (Angular team)", "https://github.com/angular/skills", "2f2b8d08818b050baaf2d0f7f2b97594f50e4f30",
            "angular-developer", "MIT", "",
            "the Angular team's official skill: signals, components, services, testing, the CLI", "angular"),
        // D703 (2): packs by area, offered where the codebase's packages show the area; each vetted to D704's bar (the
        // framework's own team, its own files changed within 12 months, a licence that allows copying), all from Microsoft's
        // `dotnet/skills` (MIT), checked 2026-12-13. Not taken: `csharp-expert`, which only routes to plugins to install.
        new("optimizing-ef-core-queries", "optimizing-ef-core-queries (Microsoft)", "https://github.com/dotnet/skills", "11b7f5ffa8d773555ec100c3a615a33aed62af3c",
            "plugins/dotnet-data/skills/optimizing-ef-core-queries", "MIT", "",
            "Microsoft's own: EF Core queries, round trips, tracking, bulk writes, DbContext lifetime, raw SQL, indexes", "efcore"),
        new("technology-selection", "technology-selection (Microsoft)", "https://github.com/dotnet/skills", "11b7f5ffa8d773555ec100c3a615a33aed62af3c",
            "plugins/dotnet-ai/skills/technology-selection", "MIT", "",
            "Microsoft's own: AI and machine learning in .NET (ML.NET, ONNX Runtime, Microsoft.Extensions.AI), picked and used", "dotnet-ai"),
        new("vectorization", "vectorization (Microsoft)", "https://github.com/dotnet/skills", "11b7f5ffa8d773555ec100c3a615a33aed62af3c",
            "plugins/dotnet-advanced/skills/vectorization", "MIT", "",
            "Microsoft's own: fast number-crunching loops in .NET (SIMD, TensorPrimitives), checked for correctness and measured", "dotnet-simd"),
        new("test-authoring", "test-authoring (Microsoft)", "https://github.com/dotnet/skills", "11b7f5ffa8d773555ec100c3a615a33aed62af3c",
            "plugins/dotnet-test/skills/test-authoring", "MIT", "",
            "Microsoft's own: writing and fixing tests (MSTest, xUnit, NUnit), following the repo's existing conventions", "dotnet-tests"),
    ];

    /// <summary>
    /// D704 (4): an area the codebase shows where no pack passes the bar. Said, never filled with a weaker pack.
    /// </summary>
    public sealed record Gap(string Stack, string Area, string Why);

    public static readonly Gap[] Gaps =
    [
        new("aspnetcore", "secure coding for a web API (input checks, sign-in and roles, secrets)",
            "no pack for writing secure ASP.NET Core code passes the bar yet: no standards body publishes one, and Trail of Bits' security packs are for reviewing code, not writing it (D704)"),
        new("flask", "Flask", "no official pack, and the best community one (about 300 stars) is under the bar (D433)"),
    ];

    /// <summary>D703 (2): areas read from a .NET project's package references (Directory.Packages.props and Directory.Build.props too).</summary>
    static readonly (string Area, string[] Packages)[] PackageAreas =
    [
        ("efcore", ["Microsoft.EntityFrameworkCore"]),
        ("dotnet-ai", ["Microsoft.ML", "Microsoft.Extensions.AI", "Microsoft.SemanticKernel", "Microsoft.Agents.AI", "OllamaSharp"]),
        ("dotnet-simd", ["System.Numerics.Tensors", "Microsoft.ML"]),
        ("dotnet-tests", ["Microsoft.NET.Test.Sdk"]),
    ];

    /// <summary>Whether a project file references a package, or one under it (<c>Microsoft.ML</c> covers <c>Microsoft.ML.OnnxRuntime</c>).</summary>
    static bool References(string project, string package) =>
        Regex.IsMatch(project, $@"Include\s*=\s*""{Regex.Escape(package)}(\.[^""]*)?""", RegexOptions.IgnoreCase);

    /// <summary>The stacks and areas a repo uses, from its tracked files: an ASP.NET Core project (the web SDK or a Microsoft.AspNetCore reference), React or Angular in a package.json, Flask in Python requirements, and D703's areas from .NET package references.</summary>
    public static List<string> Detect(string root)
    {
        var r = Git.Run(root, "ls-files", "-z");
        if (!r.Ok) return [];
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var f in r.Out.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (f.Split('/').Contains("node_modules")) continue;
            var name = System.IO.Path.GetFileName(f);
            var path = System.IO.Path.Combine(root, f);
            if (!File.Exists(path)) continue;
            string Text() { try { return File.ReadAllText(path); } catch (IOException) { return ""; } }
            if (name.EndsWith(".csproj", StringComparison.Ordinal) || name is "Directory.Packages.props" or "Directory.Build.props")
            {
                var proj = Text();
                if (name.EndsWith(".csproj", StringComparison.Ordinal) && (proj.Contains("Microsoft.NET.Sdk.Web", StringComparison.Ordinal) || proj.Contains("Microsoft.AspNetCore", StringComparison.Ordinal))) found.Add("aspnetcore");
                foreach (var (area, packages) in PackageAreas)
                    if (packages.Any(p => References(proj, p))) found.Add(area);
            }
            else if (name == "angular.json") found.Add("angular");
            else if (name == "package.json")
            {
                var t = Text();
                if (t.Contains("\"@angular/core\"", StringComparison.Ordinal)) found.Add("angular");
                if (t.Contains("\"react\"", StringComparison.Ordinal)) found.Add("react");
            }
            else if ((name.StartsWith("requirements", StringComparison.Ordinal) && name.EndsWith(".txt", StringComparison.Ordinal)) || name == "pyproject.toml")
                if (Regex.IsMatch(Text(), @"(?im)^\s*""?flask\b")) found.Add("flask");
        }
        return [.. found];
    }

    /// <summary>
    /// Copies one stack pack into <c>.claude/skills/&lt;id&gt;/</c>, unchanged, with its licence and <c>PINNED.md</c>; refuses
    /// over an existing one unless <paramref name="update"/>. Nothing is committed: the developer reads the flags and commits.
    /// </summary>
    public static JsonObject AddPack(string root, string id, bool update)
    {
        var pack = AllowList.FirstOrDefault(p => p.Id == id && p.Stage == "")
            ?? throw new StangentException("usage", $"`{id}` isn't on the allow-list: `stangent skills packs` lists what is.", ExitCodes.Usage);
        var dest = System.IO.Path.Combine(root, ProjectInstructions.SkillsDir, pack.Id);
        if (Directory.Exists(dest) && !update)
            throw new StangentException("skill_exists", $"`{ProjectInstructions.SkillsDir}/{pack.Id}/` exists; `--update` replaces it with the allow-list's commit.", ExitCodes.Usage);
        var flags = new JsonArray();
        foreach (var f in Install(root, pack, dest)) flags.Add(new JsonObject { ["kind"] = f.Kind, ["at"] = f.Line > 0 ? $"{f.File}:{f.Line}" : f.File, ["text"] = f.Text });
        return new JsonObject
        {
            ["skill"] = $"{ProjectInstructions.SkillsDir}/{pack.Id}/", ["pack"] = pack.Name, ["commit"] = pack.Commit[..7], ["licence"] = pack.License,
            ["stackDetected"] = pack.Stack is { } st && Detect(root).Contains(st), ["flags"] = flags,
            ["next"] = "Read the flagged lines and the skill, then commit the folder: the commit is the confirmation (D424 (3)).",
        };
    }

    public const string DesignSkill = "ui-design";
    public const string PinFile = "PINNED.md";

    public static string Cache(string root) => System.IO.Path.Combine(root, ".stangent", "skills", "cache");

    /// <summary>The pack's folder at its pinned commit, fetched once into stangent's cache (a shallow fetch of that commit).</summary>
    public static string Fetch(string root, Pack pack)
    {
        var dir = System.IO.Path.Combine(Cache(root), pack.Id, pack.Commit);
        var folder = System.IO.Path.Combine(dir, pack.Path);
        var done = System.IO.Path.Combine(dir, ".stangent-fetched");
        if (File.Exists(done) && Directory.Exists(folder)) return folder;   // a fetch cut off midway has no marker
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        Directory.CreateDirectory(dir);
        foreach (var args in new[]
        {
            new[] { "init", "-q" },
            ["remote", "add", "origin", pack.Repo],
            ["fetch", "-q", "--depth", "1", "origin", pack.Commit],
            ["-c", "advice.detachedHead=false", "checkout", "-q", "FETCH_HEAD"],
        })
        {
            var r = Git.Run(dir, args);
            if (!r.Ok)
            {
                Directory.Delete(dir, recursive: true);
                throw new StangentException("fetch_failed", $"Couldn't fetch {pack.Name} at {pack.Commit[..7]} from {pack.Repo}: {r.Err.Trim()}", ExitCodes.Failed);
            }
        }
        if (!Directory.Exists(folder))
            throw new StangentException("fetch_failed", $"{pack.Name} at {pack.Commit[..7]} has no `{pack.Path}`: the allow-list entry is wrong.", ExitCodes.Failed);
        File.WriteAllText(done, pack.Commit);
        return folder;
    }

    /// <summary>A line code flags for a person to read: what kind, where.</summary>
    public sealed record Flag(string Kind, string File, int Line, string Text);

    /// <summary>
    /// Text in a skill's Markdown that tells an agent to run something, fetch something or touch a secret. Code doesn't judge
    /// it; it lists it (D424 (2)). Scripts themselves are listed by name: a skill that ships code ships what it runs.
    /// </summary>
    public static List<Flag> Flags(string folder, string? relativeTo = null)
    {
        var flags = new List<Flag>();
        var baseDir = relativeTo ?? folder;
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var rel = System.IO.Path.GetRelativePath(baseDir, file).Replace('\\', '/');
            if (rel.Split('/').Contains(".git")) continue;
            var ext = System.IO.Path.GetExtension(file).ToLowerInvariant();
            if (ext is ".py" or ".js" or ".mjs" or ".cjs" or ".ts" or ".sh" or ".ps1" or ".cmd" or ".bat" or "" && IsScript(file))
            {
                flags.Add(new("ships code", rel, 0, "a script the skill can tell an agent to run"));
                continue;
            }
            if (ext is not (".md" or ".txt")) continue;
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var l = lines[i];
                if (Command().IsMatch(l)) flags.Add(new("runs a command", rel, i + 1, Trim(l)));
                else if (Url().Matches(l).Any(m => !LicenceUrl().IsMatch(m.Value))) flags.Add(new("fetches a URL", rel, i + 1, Trim(l)));
                if (Secret().IsMatch(l)) flags.Add(new("touches a secret", rel, i + 1, Trim(l)));
            }
        }
        return flags;
    }

    static bool IsScript(string file)
    {
        var ext = System.IO.Path.GetExtension(file);
        if (ext.Length > 0) return true;
        try
        {
            using var s = File.OpenRead(file);
            var head = new byte[2];
            return s.Read(head, 0, 2) == 2 && head[0] == '#' && head[1] == '!';
        }
        catch (IOException) { return false; }
    }

    static string Trim(string s) => s.Trim().Length <= 160 ? s.Trim() : s.Trim()[..157] + "…";

    /// <summary>
    /// Writes <c>.claude/skills/ui-design/</c>: the three packs copied unchanged into their stage folders, each with a
    /// <c>PINNED.md</c> (repo, commit, licence, a hash of the copy), and the conductor. Refuses over an existing one
    /// unless <paramref name="update"/>: an update replaces only the copies, never the conductor a developer may have edited.
    /// </summary>
    public static JsonObject AddDesign(string root, bool update)
    {
        var target = System.IO.Path.Combine(root, ProjectInstructions.SkillsDir, DesignSkill);
        var conductor = System.IO.Path.Combine(target, "SKILL.md");
        if (Directory.Exists(target) && !update)
            throw new StangentException("skill_exists", $"`{ProjectInstructions.SkillsDir}/{DesignSkill}/` exists; `stangent skills add {DesignSkill} --update` replaces the pinned copies (never the conductor).", ExitCodes.Usage);
        var flags = new JsonArray();
        var stages = new JsonArray();
        foreach (var pack in AllowList.Where(p => p.Stage != ""))
        {
            var dest = System.IO.Path.Combine(target, pack.Stage);
            foreach (var f in Install(root, pack, dest)) flags.Add(new JsonObject { ["kind"] = f.Kind, ["at"] = f.Line > 0 ? $"{f.File}:{f.Line}" : f.File, ["text"] = f.Text });
            stages.Add(new JsonObject { ["folder"] = pack.Stage, ["pack"] = pack.Name, ["commit"] = pack.Commit[..7], ["licence"] = pack.License });
        }
        var wroteConductor = !File.Exists(conductor);
        if (wroteConductor) File.WriteAllText(conductor, Conductor());
        return new JsonObject
        {
            ["skill"] = $"{ProjectInstructions.SkillsDir}/{DesignSkill}/", ["conductor"] = wroteConductor ? "written" : "kept", ["stages"] = stages,
            ["flags"] = flags,
            ["next"] = "Read the flagged lines and the conductor, then commit the folder: the commit is the confirmation (D424 (3)).",
        };
    }

    /// <summary>One pack copied unchanged into <paramref name="dest"/>, its licence beside it and a <c>PINNED.md</c>; its flags.</summary>
    static List<Flag> Install(string root, Pack pack, string dest)
    {
        var source = Fetch(root, pack);
        if (Directory.Exists(dest)) Directory.Delete(dest, recursive: true);
        Copy(source, dest);
        // The licence travels with the copy (Apache-2.0, MIT both ask for it); some packs carry it only in SKILL.md's front matter.
        if (!Directory.EnumerateFiles(dest).Any(f => System.IO.Path.GetFileName(f).StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase)))
            foreach (var up in Ancestors(source, System.IO.Path.Combine(Cache(root), pack.Id, pack.Commit)))
                if (Directory.EnumerateFiles(up).FirstOrDefault(f => System.IO.Path.GetFileName(f).StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase)) is { } lic)
                { File.Copy(lic, System.IO.Path.Combine(dest, "LICENSE"), overwrite: true); break; }
        var where = pack.Stage == "" ? $"`stangent skills add {pack.Id}`" : $"`stangent skills add {DesignSkill}`";
        File.WriteAllText(System.IO.Path.Combine(dest, PinFile),
            $"# {pack.Name}, pinned\n\nCopied unchanged by {where} (D424, D432). Don't edit: an update is a new copy.\n\n" +
            $"- repo: {pack.Repo}\n- commit: {pack.Commit}\n- path: {pack.Path}\n- licence: {pack.License}\n" +
            (pack.Stage == "" ? $"- for: {pack.Stack}, {pack.Why}\n" : $"- stage: {pack.Stage}, {pack.Why}\n") + $"- hash: {Hash(dest)}\n");
        return Flags(dest, root);
    }

    static IEnumerable<string> Ancestors(string dir, string top)
    {
        var d = System.IO.Path.GetDirectoryName(dir);
        var stop = System.IO.Path.GetFullPath(top);
        while (d is not null && System.IO.Path.GetFullPath(d).StartsWith(stop, StringComparison.Ordinal))
        {
            yield return d;
            d = System.IO.Path.GetDirectoryName(d);
        }
    }

    static void Copy(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var rel = System.IO.Path.GetRelativePath(from, file);
            if (rel.Split(System.IO.Path.DirectorySeparatorChar).Contains(".git")) continue;
            var dest = System.IO.Path.Combine(to, rel);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, overwrite: true);
        }
    }

    /// <summary>
    /// A hash of a copied pack (every file but PINNED.md, by path and content), to tell an edited copy from a pinned one.
    /// D436: a text file is hashed with every CRLF read as LF, so git's line-ending normalisation (<c>* text=auto</c>,
    /// <c>eol=crlf</c>) doesn't read as an edit; a file with a NUL byte in its first 8000 bytes is binary (git's own rule)
    /// and hashed as raw bytes. <paramref name="raw"/> is D432's hash, every file as raw bytes, accepted from older pins.
    /// </summary>
    public static string Hash(string folder, bool raw = false)
    {
        using var sha = SHA256.Create();
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => (Full: f, Rel: System.IO.Path.GetRelativePath(folder, f).Replace('\\', '/')))
            .Where(f => f.Rel != PinFile).OrderBy(f => f.Rel, StringComparer.Ordinal))
        {
            var name = Encoding.UTF8.GetBytes(file.Rel + "\n");
            sha.TransformBlock(name, 0, name.Length, null, 0);
            var bytes = File.ReadAllBytes(file.Full);
            if (!raw && !IsBinary(bytes)) bytes = CrlfToLf(bytes);
            sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
        }
        sha.TransformFinalBlock([], 0, 0);
        return Convert.ToHexString(sha.Hash!).ToLowerInvariant()[..16];
    }

    static bool IsBinary(byte[] bytes) => Array.IndexOf(bytes, (byte)0, 0, Math.Min(bytes.Length, 8000)) >= 0;

    static byte[] CrlfToLf(byte[] bytes)
    {
        if (Array.IndexOf(bytes, (byte)'\r') < 0) return bytes;
        var output = new List<byte>(bytes.Length);
        for (var i = 0; i < bytes.Length; i++)
            if (!(bytes[i] == '\r' && i + 1 < bytes.Length && bytes[i + 1] == '\n')) output.Add(bytes[i]);
        return [.. output];
    }

    /// <summary>
    /// <c>skills check</c>: each skill's format (front matter, a description, D430), each pinned copy against its hash, and
    /// the flagged text in every skill folder.
    /// </summary>
    public static JsonObject Check(string root, SkillUpstream.ISource? upstream = null)
    {
        var found = ProjectInstructions.Find(root);
        var problems = new JsonArray();
        foreach (var s in found.Skills) foreach (var p in s.Problems) problems.Add($"{s.Path}: {p}");
        foreach (var u in found.Untracked) problems.Add($"{u}: not committed, so no agent gets it yet");
        var pins = new JsonArray();
        var flags = new JsonArray();
        var dir = System.IO.Path.Combine(root, ProjectInstructions.SkillsDir);
        if (Directory.Exists(dir))
        {
            foreach (var pin in Directory.EnumerateFiles(dir, PinFile, SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                var folder = System.IO.Path.GetDirectoryName(pin)!;
                var want = Regex.Match(File.ReadAllText(pin), @"^- hash: (\w+)", RegexOptions.Multiline).Groups[1].Value;
                var have = Hash(folder);
                // D436: a pin written before line endings were normalised holds D432's raw hash; it still proves the copy unchanged.
                var unchanged = want == have || want == Hash(folder, raw: true);
                var rel = System.IO.Path.GetRelativePath(root, folder).Replace('\\', '/');
                pins.Add(new JsonObject { ["copy"] = rel, ["unchanged"] = unchanged });
                // The skill to re-add is the folder under .claude/skills/: ui-design for a design stage, the pack's own for a stack pack.
                var skill = System.IO.Path.GetRelativePath(dir, folder).Split(System.IO.Path.DirectorySeparatorChar)[0];
                if (!unchanged) problems.Add($"{rel}: the pinned copy was edited (hash {have}, pinned {want}); an update is a new copy, `stangent skills add {skill} --update`");
            }
            foreach (var f in Flags(dir, root)) flags.Add(new JsonObject { ["kind"] = f.Kind, ["at"] = f.Line > 0 ? $"{f.File}:{f.Line}" : f.File, ["text"] = f.Text });
        }
        return new JsonObject
        {
            ["ok"] = problems.Count == 0,
            // D703: pinned packs go to the agents too, after the repo's own; `pinned` says which are online packs.
            ["skills"] = new JsonArray([.. found.Skills.Select(s => (JsonNode)new JsonObject { ["skill"] = s.Folder, ["path"] = s.Path, ["description"] = s.Description, ["agents"] = s.Problems.Count == 0, ["pinned"] = s.Pinned })]),
            ["standing"] = new JsonArray([.. found.Standing.Select(s => (JsonNode)s.Path)]),
            ["pinned"] = pins, ["flags"] = flags, ["problems"] = problems,
            // D704 (2): each pinned copy against its own files upstream; a person updates, never code. Not a problem: a
            // pack that changed upstream still works as committed.
            ["upstream"] = upstream is null ? null : SkillUpstream.Copies(root, upstream, DateTimeOffset.UtcNow),
        };
    }

    public static string Conductor() => """
        ---
        name: ui-design
        description: Designing, building or reviewing UI in this project (pages, components, styles, colours, spacing, motion, accessibility). Use before changing any screen or style; it says which design stage to read and holds the project's design system.
        ---

        # UI design in this project

        One skill in three stages, so the packs work in turn instead of competing (D424 (5)). **The project's `DESIGN.md` wins
        over every stage's own taste**: its tokens (in the files its front matter names) are the only colours, sizes and spacing
        to use, and its `legacy` values may stay where they are but new code never copies them (stangent's style check fails a
        new use).

        | stage | when | read |
        |---|---|---|
        | before | deciding how something should look or behave: a new screen, a redesign, a style or palette question, UX rules | `before/SKILL.md` (UI UX Pro Max) |
        | during | building or changing the interface | `during/SKILL.md` (frontend-design) |
        | after | checking what was built: critique, accessibility audit, polish | `after/SKILL.md` (impeccable) |

        Read only the stage you're in. Paths inside a stage's `SKILL.md` are relative to that stage's folder (its `scripts/`
        are `before/scripts/`, `after/scripts/`). A stage written for its own plugin names its home differently: read
        `${CLAUDE_PLUGIN_ROOT}/.claude/skills/ui-ux-pro-max/` as `.claude/skills/ui-design/before/`, and
        `.claude/skills/impeccable/` as `.claude/skills/ui-design/after/`. Where a stage proposes new colours, fonts or a new
        style, keep to `DESIGN.md` instead, and say what you'd change for a developer to decide.

        Each stage folder is a pinned copy (`PINNED.md` gives its repo and commit). Don't edit them: an update is a new copy,
        `stangent skills add ui-design --update`, which keeps this file.
        """;

    [GeneratedRegex(@"(^\s*(\$ |>\s*)?(python3?|node|npx|npm|pnpm|yarn|bun|bash|sh|zsh|curl|wget|pip3?|uvx?|deno|chmod|rm|git)\s)|`(python3?|node|npx|npm|bash|sh|curl|wget|pip3?)\s[^`]*`")]
    private static partial Regex Command();

    [GeneratedRegex(@"https?://[^\s)>\]`'""]+")]
    private static partial Regex Url();

    [GeneratedRegex(@"apache\.org/licenses|opensource\.org|creativecommons\.org", RegexOptions.IgnoreCase)]
    private static partial Regex LicenceUrl();

    [GeneratedRegex(@"\b(API[_-]?KEY|SECRET[_-]?KEY|client[_-]?secret|PASSWORD|credentials?|ssh[-_ ]key|(access|auth|api|bearer|github|npm|personal)[_ -]?token)\b|(^|[\s`'""/])\.env\b", RegexOptions.IgnoreCase)]
    private static partial Regex Secret();
}
