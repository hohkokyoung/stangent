using System.Text.RegularExpressions;
using Stangent.Core;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Stangent.Tickets.Design;

/// <summary>
/// D429 (2): <c>DESIGN.md</c> at the repo's root, the design system people decide, in git. Its front matter is what code
/// reads: <c>tokens</c> (the app's own central files, D429 (4)), <c>legacy</c> (values the app still uses but new code
/// may not, D429 (3)); its body is the rules and reasons, for people and agents.
/// </summary>
public static partial class DesignDoc
{
    public const string FileName = "DESIGN.md";

    public sealed class Front
    {
        public List<string> Tokens { get; set; } = [];
        public List<string> Legacy { get; set; } = [];
    }

    public sealed record Doc(Front Front, string Body, string Path);

    static readonly IDeserializer Reader = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).IgnoreUnmatchedProperties().Build();

    /// <summary>The repo's DESIGN.md, or null when it has none. A broken front matter is an error, never ignored.</summary>
    public static Doc? Load(string root)
    {
        var path = System.IO.Path.Combine(root, FileName);
        if (!File.Exists(path)) return null;
        var text = File.ReadAllText(path).Replace("\r\n", "\n");
        var m = FrontMatter().Match(text);
        if (!m.Success) return new(new Front(), text, path);
        try
        {
            var front = Reader.Deserialize<Front>(m.Groups[1].Value) ?? new Front();
            front.Tokens ??= [];
            front.Legacy ??= [];
            return new(front, text[m.Length..], path);
        }
        catch (YamlException e)
        {
            throw new StangentException("invalid_design", $"{FileName}'s front matter isn't valid YAML: {e.Message}", ExitCodes.Usage);
        }
    }

    public static Doc LoadOrFail(string root) => Load(root)
        ?? throw new StangentException("no_design", $"No {FileName} at the repo's root: `stangent design init` drafts one from the app's own CSS (D429).", ExitCodes.Usage);

    /// <summary>A legacy value as the check compares it: lower case, spaces collapsed.</summary>
    public static string Normal(string value) => Regex.Replace(value.Trim().ToLowerInvariant(), @"\s+", " ");

    [GeneratedRegex(@"\A---\n(.*?)\n---\n?", RegexOptions.Singleline)]
    private static partial Regex FrontMatter();
}
