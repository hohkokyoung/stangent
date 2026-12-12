using System.Text;
using System.Text.RegularExpressions;
using Stangent.Tickets.Fix;

namespace Stangent.Tickets.Skills;

/// <summary>
/// D424 (2), D430: the repo's own instructions for agents. Its standing files (<c>CLAUDE.md</c>, <c>.claude/CLAUDE.md</c>,
/// <c>AGENTS.md</c> at the root) and its skills (<c>.claude/skills/&lt;folder&gt;/SKILL.md</c>, one folder deep, as Claude Code
/// finds them). Only files git tracks count: committing one is the developer's confirmation (D7, D424 (3)). Code puts them in
/// an agent's input; it never loads them through Claude Code, whose own skills would come too.
/// </summary>
public static partial class ProjectInstructions
{
    public static readonly string[] StandingFiles = ["CLAUDE.md", ".claude/CLAUDE.md", "AGENTS.md"];
    public const string SkillsDir = ".claude/skills";

    /// <summary>A standing file is cut here, the rest named for the agent to read: a huge one would crowd the bug out.</summary>
    public const int StandingCap = 16_000;

    public sealed record Standing(string Path, string Text);

    /// <summary>
    /// One skill: its folder (Claude Code's id for it), its <c>description</c>, its path, what's wrong with it, and whether
    /// it is made of pinned online packs (a <c>PINNED.md</c> anywhere in its folder: a stack pack, or <c>ui-design</c>'s stages).
    /// </summary>
    public sealed record Skill(string Folder, string? Description, string Path, List<string> Problems, bool Pinned = false);

    public sealed record Found(List<Standing> Standing, List<Skill> Skills, List<string> Untracked)
    {
        public bool Empty => Standing.Count == 0 && Skills.Count == 0;

        /// <summary>
        /// The skills an agent is given: every well-formed one, the repo's own first and pinned online packs last. D703
        /// reversed D435, which had left pinned packs out after a test on backend bugs only, none touching the API or the UI:
        /// the agent reads the list and opens only what fits, at about 3% more input a call.
        /// </summary>
        public List<Skill> ForAgents => Skills.Where(s => s.Problems.Count == 0).OrderBy(s => s.Pinned).ToList();
    }

    public const string PinFile = "PINNED.md";

    /// <summary>
    /// What <paramref name="root"/> holds, read from its files at their tracked paths. Untracked ones are listed apart so a
    /// report can say they were left out (D111), never fed. Outside git (a test folder) nothing is tracked and nothing counts.
    /// </summary>
    public static Found Find(string root)
    {
        var tracked = Tracked(root);
        var standing = new List<Standing>();
        var untracked = new List<string>();
        foreach (var file in StandingFiles)
        {
            var path = Path.Combine(root, file);
            if (!File.Exists(path)) continue;
            if (!tracked.Contains(file)) { untracked.Add(file); continue; }
            standing.Add(new(file, File.ReadAllText(path)));
        }
        var skills = new List<Skill>();
        var dir = Path.Combine(root, SkillsDir);
        if (Directory.Exists(dir))
            foreach (var folder in Directory.GetDirectories(dir).Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileName(folder);
                var rel = $"{SkillsDir}/{name}/SKILL.md";
                if (!File.Exists(Path.Combine(root, rel))) continue;
                if (!tracked.Contains(rel)) { untracked.Add(rel); continue; }
                var (description, problems) = Parse(File.ReadAllText(Path.Combine(root, rel)));
                var pinned = Directory.EnumerateFiles(folder, PinFile, SearchOption.AllDirectories).Any();
                skills.Add(new(name, description, rel, problems, pinned));
            }
        // D429: the design system, read for a change that touches UI.
        if (File.Exists(Path.Combine(root, DesignFile)))
        {
            if (tracked.Contains(DesignFile)) skills.Add(new(DesignSkill, "The app's design system: read before changing styles, colours, spacing or components; use its tokens, never its legacy values.", DesignFile, []));
            else untracked.Add(DesignFile);
        }
        return new(standing, skills, untracked);
    }

    public const string DesignFile = "DESIGN.md";
    const string DesignSkill = "design system";

    /// <summary>The <c>description</c> in a SKILL.md's front matter, and what's wrong with the file as a skill.</summary>
    public static (string? Description, List<string> Problems) Parse(string text)
    {
        var problems = new List<string>();
        var m = FrontMatter().Match(text.Replace("\r\n", "\n"));
        if (!m.Success) return (null, ["no front matter (`---` lines with a `description:`)"]);
        string? description = null;
        var lines = m.Groups[1].Value.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var d = Field().Match(lines[i]);
            if (!d.Success || d.Groups[1].Value != "description") continue;
            var value = d.Groups[2].Value.Trim();
            if (value is "" or ">" or "|" or ">-" or "|-")
            {
                // A YAML block: the indented lines that follow.
                var block = lines.Skip(i + 1).TakeWhile(l => l.StartsWith(' ') || l.StartsWith('\t')).Select(l => l.Trim());
                value = string.Join(' ', block);
            }
            description = value.Trim('"', '\'');
        }
        if (string.IsNullOrWhiteSpace(description)) { problems.Add("no `description:` in its front matter"); description = null; }
        return (description, problems);
    }

    /// <summary>
    /// The input section an agent gets, or null when the repo has none. <paramref name="readFrom"/> says where the agent's
    /// Read tool finds the files (its worktree, or the repo).
    /// </summary>
    public static string? Markdown(Found found, string readFrom)
    {
        var usable = found.ForAgents;
        if (found.Standing.Count == 0 && usable.Count == 0) return null;
        var sb = new StringBuilder("# The project's own instructions (D424)\n\n");
        sb.Append("The repo's developers wrote these for agents working in it. Follow them where they apply to your change; where one ");
        sb.Append("disagrees with your instructions above, your instructions and limits win (you never commit, push or open a pull request). ");
        sb.Append("Don't edit these files.\n\n");
        // D703 (4): when two disagree, the repo's own word wins over a pack written for every project.
        sb.Append("Where two of them disagree, the repo's own files win (`CLAUDE.md`, `AGENTS.md`, `DESIGN.md`), then its own skills, ");
        sb.Append("then the online packs (marked below): a pack is general advice, the repo's files are this team's decisions.\n\n");
        foreach (var s in found.Standing)
        {
            sb.Append($"## `{s.Path}`\n\n");
            var text = s.Text.TrimEnd('\n');
            if (text.Length > StandingCap)
                text = text[..StandingCap] + $"\n\n[… cut at {StandingCap} characters: read the rest in `{s.Path}`]";
            sb.Append("````markdown\n").Append(text).Append("\n````\n\n");
        }
        if (usable.Count > 0)
        {
            sb.Append($"## Skills\n\nEach is a file of practices for one topic. Before you edit, read (with Read, under `{readFrom}`) every one whose description fits the change; skip the rest.\n\n");
            sb.Append("| skill | when it applies | read |\n|---|---|---|\n");
            foreach (var s in usable) sb.Append($"| {s.Folder}{(s.Pinned ? " (online pack)" : "")} | {s.Description!.Replace("|", "\\|")} | `{s.Path}` |\n");
            sb.Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>The paths an agent may read but never edit: the standing files and every skill folder.</summary>
    public static IEnumerable<string> Protected(Found found) =>
        found.Standing.Select(s => s.Path).Concat(found.Skills.Select(s => s.Path == DesignFile ? DesignFile : $"{SkillsDir}/{s.Folder}/**"));

    static HashSet<string> Tracked(string root)
    {
        var r = Git.Run(root, "ls-files", "-z", "--full-name", "--", "CLAUDE.md", ".claude/CLAUDE.md", "AGENTS.md", "DESIGN.md", SkillsDir);
        if (!r.Ok) return [];
        // --full-name is from the git root; the repo may sit below it.
        var prefix = Git.Run(root, "rev-parse", "--show-prefix").Out.Trim();
        return r.Out.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.StartsWith(prefix, StringComparison.Ordinal) ? p[prefix.Length..] : p).ToHashSet(StringComparer.Ordinal);
    }

    [GeneratedRegex(@"\A---\n(.*?)\n---(\n|\z)", RegexOptions.Singleline)]
    private static partial Regex FrontMatter();

    [GeneratedRegex(@"^([A-Za-z_-]+):\s*(.*)$")]
    private static partial Regex Field();
}
