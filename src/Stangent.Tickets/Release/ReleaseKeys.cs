using System.Text.RegularExpressions;

namespace Stangent.Tickets.Release;

/// <summary>
/// Ticket keys in commit messages and branch names (D615 (1)). Only keys of the release's own Jira projects (and
/// <c>tickets.projects</c>) are read, so <c>UTF-8</c> or <c>SHA-256</c> in a message is never a ticket. Branch names are read
/// in any case (<c>feature/proj-12-login</c> is PROJ-12); keys come back upper-case.
/// </summary>
public sealed partial class ReleaseKeys
{
    readonly Regex key;

    public ReleaseKeys(IEnumerable<string> projects)
    {
        var list = projects.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(Regex.Escape).ToList();
        key = new Regex($"(?<![A-Za-z0-9])({string.Join('|', list)})-([1-9][0-9]*)(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public static string Project(string key) => key[..key.LastIndexOf('-')];

    /// <summary>Every key in <paramref name="text"/>, in order of first appearance.</summary>
    public List<string> In(string text) =>
        [.. key.Matches(text).Select(m => $"{m.Groups[1].Value.ToUpperInvariant()}-{m.Groups[2].Value}").Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// The keys a merge commit names for the work it brought, and where: the merged branch's name (<c>Merge branch
    /// 'feature/PROJ-12-login'</c>, <c>Merge pull request #5 from org/feature/PROJ-12</c>) and the lines under the subject
    /// (where GitHub and GitLab put the MR's title). Never the branch merged into, so a back-merge of <c>dev</c> into
    /// <c>feature/PROJ-12</c> gives nothing.
    /// </summary>
    public (List<string> Keys, string Where) InMerge(string message, string? source = null)
    {
        var lines = message.Split('\n');
        var subject = lines[0];
        var body = string.Join('\n', lines.Skip(1));
        var branch = MergedBranch(subject);
        var keys = new List<string>();
        // A back-merge brings the source's own work into a feature branch: it names nothing, whatever its body says. Known by
        // the branch it merged being the source (`dev`, `origin/dev`, GitHub's `acme/dev`), or by a key only on the side merged into.
        if (branch is not null && (IsBranch(branch, source) || (In(branch).Count == 0 && In(IntoPart().Match(subject).Value).Count > 0)))
            return ([], $"branch {branch}");
        if (branch is not null) keys.AddRange(In(branch));
        else keys.AddRange(In(IntoCut().Replace(subject, "")));
        foreach (var k in In(body)) if (!keys.Contains(k)) keys.Add(k);
        return (keys, branch is null ? $"merge \"{subject}\"" : $"branch {branch}");
    }

    static bool IsBranch(string branch, string? source)
    {
        if (source is null) return false;
        var name = source.StartsWith("refs/heads/", StringComparison.Ordinal) ? source[11..]
            : source.StartsWith("origin/", StringComparison.Ordinal) ? source[7..] : source;
        return branch == name || branch.EndsWith("/" + name, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\binto\b.*$")]
    private static partial Regex IntoPart();

    static string? MergedBranch(string subject)
    {
        foreach (var pattern in new[] { BranchMerge(), PullMerge() })
            if (pattern.Match(subject) is { Success: true } m) return m.Groups[1].Value;
        return null;
    }

    [GeneratedRegex(@"^Merge (?:remote-tracking )?branch '([^']+)'")]
    private static partial Regex BranchMerge();

    [GeneratedRegex(@"^Merge pull request #\d+ from (\S+)")]
    private static partial Regex PullMerge();

    [GeneratedRegex(@"\binto\b.*$")]
    private static partial Regex IntoCut();
}
