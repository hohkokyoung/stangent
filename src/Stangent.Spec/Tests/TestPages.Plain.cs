using System.Text.RegularExpressions;

namespace Stangent.Spec.Tests;

/// <summary>
/// D791: the code's own words for a rule, said as a sentence by a fixed table (no AI), where a behaviour has not been worded by the writer: "answers
/// Unauthorized (2 ways)" is "Refuses someone not signed in, or not allowed (in 2 places)." What the table doesn't know stays as the code has it.
/// Only what is shown: a rule is still kept and answered by the code's words (<c>RuleKey</c>).
/// </summary>
public static partial class TestPages
{
    const int PlainCode = 90;

    [GeneratedRegex(@" \((\d+) ways\)$")]
    private static partial Regex WaysRx();

    /// <summary>An answer by its name or number, and the filter that gives it: <c>answers 400 for DisallowRole(roles = ["Read Only"])</c>.</summary>
    [GeneratedRegex(@"^answers (\w+)(?: for (\w+)(?:\((.*)\))?)?$", RegexOptions.Singleline)]
    private static partial Regex AnswersRx();

    [GeneratedRegex(@"^throws (?:an exception|(\w+))$")]
    private static partial Regex ThrowsRx();

    [GeneratedRegex(@"^sends the user elsewhere \((.*)\)$", RegexOptions.Singleline)]
    private static partial Regex SendsRx();

    [GeneratedRegex(@"^\[?\s*['""]([^'""]*)['""]\s*\]?$")]
    private static partial Regex OneAddressRx();

    [GeneratedRegex(@"^only users (?:meeting policy|in role) (.+?)(?: may run (\S+))?$")]
    private static partial Regex RoleRuleRx();

    [GeneratedRegex(@"\broles?\s*=\s*\[?([^\])]*)", RegexOptions.IgnoreCase)]
    private static partial Regex RolesArgRx();

    /// <summary>The guards' kinds (<c>TestCases.Gates</c>), each before its code.</summary>
    [GeneratedRegex(@"^([a-z][a-z' ]+): (.+)$", RegexOptions.Singleline)]
    private static partial Regex GuardRx();

    static string Ticked(string code)
    {
        var one = SpacesRx().Replace(code, " ").Trim().Replace('`', '\'');
        return $"`{(one.Length > PlainCode ? one[..PlainCode].TrimEnd() + "…" : one)}`";
    }

    /// <summary>The sentence for a rule in the code's words; <c>Code</c> when the table has none and the words stand as they are.</summary>
    public static (string Text, bool Code) Plain(string label)
    {
        var ways = WaysRx().Match(label);
        var said = ways.Success ? label[..ways.Index] : label;
        var places = ways.Success ? $" (in {ways.Groups[1].Value} places)" : "";
        if (AnswersRx().Match(said) is { Success: true } a)
        {
            var what = a.Groups[1].Value switch
            {
                "Unauthorized" or "401" or "Challenge" => "Refuses someone not signed in, or not allowed",
                "Forbid" or "403" => "Refuses someone not allowed",
                "NotFound" or "404" => "Answers that it doesn't exist",
                "BadRequest" or "400" => "Refuses the request",
                "Conflict" or "409" => "Refuses it because it clashes with what is there", "500" => "Answers that something went wrong",
                _ => null,
            };
            if (what is null) return (label, true);
            var roles = RolesArgRx().Match(a.Groups[3].Value) is { Success: true } r ? r.Groups[1].Value.Replace("\"", "", StringComparison.Ordinal).Trim() : "";
            var check = a.Groups[2].Success ? $": the {Ticked(a.Groups[2].Value)} check{(roles.Length > 0 ? $" ({roles})" : "")}" : "";
            return ($"{what}{places}{check}.", false);
        }
        if (ThrowsRx().Match(said) is { Success: true } t) return ($"Stops with an error{places}{(t.Groups[1].Success ? $": {Ticked(t.Groups[1].Value)}" : "")}.", false);
        if (SendsRx().Match(said) is { Success: true } s)
            return (OneAddressRx().Match(s.Groups[1].Value) is { Success: true } to ? $"Sends the user to {Ticked(to.Groups[1].Value)}{places}." : $"Sends the user to another page{places}: {Ticked(s.Groups[1].Value)}.", false);
        if (RoleRuleRx().Match(said) is { Success: true } u)
            return ($"Only users with {Ticked(u.Groups[1].Value)} may {(u.Groups[2].Success ? $"run {Ticked(u.Groups[2].Value)}" : "do this")}.", false);
        if (GuardRx().Match(said) is { Success: true } g) return ($"{char.ToUpperInvariant(g.Groups[1].Value[0])}{g.Groups[1].Value[1..]}: {Ticked(g.Groups[2].Value)}", false);
        return (label, true);
    }
}
