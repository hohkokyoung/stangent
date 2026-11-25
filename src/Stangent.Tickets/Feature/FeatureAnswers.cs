using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Spec.Pages;

namespace Stangent.Tickets.Feature;

/// <summary>
/// D471: a ticket too thin to test gets its answers in Jira. When the test writer asks (D453), code writes its checked
/// questions as a comment draft (<c>drafts/feature-&lt;tone&gt;.json</c>, <c>ticket-update</c> v1, kind <c>feature</c>; no AI:
/// the questions are already checked), and a person posts it with <c>stangent ticket post &lt;KEY&gt; feature</c> (D74). On
/// each pull, every comment after the posted one (stangent's own posts left out) is read at its current text, so an edit
/// counts: a line <c>Answer N:</c> answers question N (<c>yes</c> takes the proposal), <c>Answers: yes to all</c> takes
/// every proposal, and a reply with neither goes to the writer whole, in the person's words. Each person's latest answer
/// to a question counts; people whose latest answers differ are listed and nothing is taken. Code only.
/// </summary>
public static partial class FeatureAnswers
{
    /// <summary>The draft's kind: posted as <c>stangent ticket post &lt;KEY&gt; feature</c>.</summary>
    public const string Kind = "feature";

    /// <summary>The words the posted comment ends with: how to answer.</summary>
    public const string HowToAnswer = "Reply in a comment, one line per answer: `Answer 1: yes` takes the proposed answer, `Answer 1: <your answer>` gives your own, and `Answers: yes to all` takes every proposal. Any other reply is read as your answer in your own words.";

    /// <summary>What ties a posted comment to one round of questions: their hash, kept as the draft's <c>inputs</c>.</summary>
    public static string QuestionsHash(JsonArray questions) =>
        CanonicalJson.Hash(new JsonArray([.. questions.OfType<JsonObject>().Select(q => (JsonNode)new JsonObject
        {
            ["n"] = (int)q["n"]!, ["question"] = (string)q["question"]!, ["proposed"] = (string)q["proposed"]!, ["quote"] = (string)q["quote"]!,
        })]).ToJsonString());

    // ---- the draft ----

    /// <summary>The comment's text: the questions as the writer asked them, each with its proposal and the ticket's words.</summary>
    public static string Text(string key, JsonArray questions)
    {
        var sb = new StringBuilder($"**Before acceptance tests can be written for {key}, the test writer needs these answered.** The ticket doesn't say, so each question has a proposed answer.\n\n");
        foreach (var q in questions.OfType<JsonObject>())
            sb.Append($"{q["n"]}. {q["question"]}\n   - Proposed: {q["proposed"]}\n   - About: “{q["quote"]}”\n");
        sb.Append('\n').Append(HowToAnswer);
        return sb.ToString();
    }

    /// <summary>
    /// Writes the questions draft for a person to post, in the repo's tone, replacing a draft for an earlier round that
    /// wasn't posted. A posted draft for another round is kept as it is (its <c>posted</c> stays the record of what was asked).
    /// </summary>
    public static JsonObject WriteDraft(StangentRepo repo, TicketPaths paths, JsonArray questions)
    {
        var tone = repo.Config.Tickets.Tone is "client" ? "client" : "internal";
        var file = TicketDrafts.JsonPath(paths, Kind, tone);
        var hash = QuestionsHash(questions);
        if (PageRun.LoadJson(file) is JsonObject existing && (string?)existing["inputs"] == hash) return existing;
        if (PageRun.LoadJson(file) is JsonObject { } old && old["posted"] is JsonObject)
            Quotes.WriteAtomic(Path.Combine(TicketDrafts.Dir(paths), $"{Kind}-{tone}.{Regex.Replace((string)old["inputs"]!, "[^A-Za-z0-9]", "")[^12..]}.json"), CanonicalJson.Serialize(old));
        // Not checked by an AI step: the questions are the test writer's, each quote checked word for word (D453).
        return TicketDrafts.SaveCodeDraft(repo, paths, Kind, tone, Text(paths.Key, questions), hash,
            questions.OfType<JsonObject>().Select(q => $"{q["n"]}. {q["question"]}"));
    }

    /// <summary>Whether a feature draft still asks the open questions: null when it does, otherwise why not (D108).</summary>
    public static string? NotCurrent(TicketPaths paths, JsonObject draft)
    {
        var record = AcceptanceTests.Load(paths);
        if ((string?)record?["status"] != "questions" || record!["questions"] is not JsonArray questions)
            return "The test writer's questions this draft asks are no longer open (the tests have been written since, or the record is gone).";
        return QuestionsHash(questions) == (string?)draft["inputs"] ? null
            : "The test writer has asked other questions since this draft was written: post the new one.";
    }

    /// <summary>Every comment stangent posted on this ticket (any draft, any round): never read as a reply, never a quote.</summary>
    public static HashSet<string> OwnComments(TicketPaths paths)
    {
        var dir = TicketDrafts.Dir(paths);
        if (!Directory.Exists(dir)) return new HashSet<string>(StringComparer.Ordinal);
        return Directory.GetFiles(dir, "*.json").Select(f => PageRun.LoadJson(f) as JsonObject)
            .Select(d => (string?)d?["posted"]?["commentId"]).OfType<string>().ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The pulled ticket without stangent's own posted comments: what a criterion or a question may quote. A
    /// question quoting the writer's own earlier question would quote itself.</summary>
    public static JsonObject WithoutOwn(TicketPaths paths, JsonObject pulled)
    {
        var own = OwnComments(paths);
        if (own.Count == 0) return pulled;
        var copy = pulled.DeepClone().AsObject();
        copy["comments"] = new JsonArray([.. pulled["comments"]!.AsArray().OfType<JsonObject>().Where(c => !own.Contains((string)c["id"]!)).Select(c => c.DeepClone())]);
        return copy;
    }

    // ---- the replies ----

    [GeneratedRegex(@"^\s*(?:(?:[-•]|\d+[.)])\s+)?[*_]{0,2}answer\s*(?<n>\d+)[*_]{0,2}\s*:[*_]{0,2}(?<text>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex AnswerLine();

    [GeneratedRegex(@"^\s*(?:(?:[-•]|\d+[.)])\s+)?[*_]{0,2}answers[*_]{0,2}\s*:[*_]{0,2}\s*[*_`]*\s*yes(?:\s*,?\s*to all)?\s*[.!]?\s*[*_`]*\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex YesToAll();

    [GeneratedRegex(@"^\s*yes\s*[.!]?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Yes();

    static string Strip(string s) => s.Trim().Trim('*', '_', '`').Trim();

    /// <summary>One person's answer to one question.</summary>
    sealed record Said(int N, string Words, string Author, string Comment, bool TookProposal);

    /// <summary>
    /// What the ticket's comments answer, for the open questions of <c>acceptance-tests.json</c>. <c>state</c>: <c>none</c>
    /// (no questions are open), <c>not-posted</c> (the questions draft isn't posted), <c>waiting</c> (posted, no reply yet),
    /// <c>open</c> (some questions still have no answer), <c>listed</c> (people's answers differ: a person settles it),
    /// <c>answered</c> (every question answered, or a reply in the person's own words came; <c>hint</c> is what the writer
    /// gets).
    /// </summary>
    public static JsonObject Read(StangentRepo repo, string key, JsonObject pulled)
    {
        var paths = new TicketPaths(repo.Root, key);
        var record = AcceptanceTests.Load(paths);
        if ((string?)record?["status"] != "questions" || record!["questions"] is not JsonArray { Count: > 0 } questions)
            return new JsonObject { ["state"] = "none", ["summary"] = "The test writer has no open questions on this ticket." };
        var hash = QuestionsHash(questions);
        var dir = TicketDrafts.Dir(paths);
        var askers = (Directory.Exists(dir) ? Directory.GetFiles(dir, $"{Kind}-*.json") : [])
            .Select(f => PageRun.LoadJson(f) as JsonObject).OfType<JsonObject>()
            .Where(d => (string?)d["kind"] == Kind && (string?)d["inputs"] == hash && d["posted"] is JsonObject)
            .OrderBy(d => (string?)d["posted"]!["at"], StringComparer.Ordinal).ToList();
        if (askers.Count == 0)
            return new JsonObject
            {
                ["state"] = "not-posted",
                ["summary"] = $"The test writer's {questions.Count} question(s) aren't on the ticket yet: read the draft, then `stangent ticket post {paths.Key} {Kind}` (D471). Or answer them yourself with `stangent feature tests {paths.Key} --hint \"…\"`.",
            };
        var asked = new JsonArray([.. askers.Select(d => (JsonNode)new JsonObject { ["comment"] = (string)d["posted"]!["commentId"]!, ["at"] = (string)d["posted"]!["at"]!, ["by"] = (string?)d["posted"]!["by"] })]);

        // The comments after it: by their place after the posted comment, or, when Jira no longer lists it, by time.
        var own = OwnComments(paths);
        var comments = pulled["comments"]!.AsArray().OfType<JsonObject>().ToList();
        var places = askers.Select(d => comments.FindIndex(c => (string?)c["id"] == (string)d["posted"]!["commentId"]!)).Where(i => i >= 0).ToList();
        var after = places.Count > 0 ? comments.Skip(places.Min() + 1).ToList()
            : comments.Where(c => Later((string?)c["created"], (string)askers[0]["posted"]!["at"]!)).ToList();

        var byN = questions.OfType<JsonObject>().ToDictionary(q => (int)q["n"]!);
        var said = new List<Said>();
        var words = new JsonArray();
        var notRead = new JsonArray();
        // A copy of the questions themselves (posted again by hand) answers nothing.
        var ownTexts = askers.Select(d => ((string)d["text"]!).Replace("\r\n", "\n").Trim()).ToHashSet(StringComparer.Ordinal);
        foreach (var c in after.Where(c => !own.Contains((string)c["id"]!) && !ownTexts.Contains(((string?)c["text"] ?? "").Replace("\r\n", "\n").Trim())))
        {
            var id = (string)c["id"]!;
            var author = (string?)c["author"] ?? "";
            var text = ((string?)c["text"] ?? "").Replace("\r\n", "\n");
            var marked = false;
            foreach (var line in text.Split('\n'))
            {
                if (YesToAll().IsMatch(line))
                {
                    marked = true;
                    foreach (var q in byN.Values) said.Add(new Said((int)q["n"]!, (string)q["proposed"]!, author, id, true));
                    continue;
                }
                if (AnswerLine().Match(line) is not { Success: true } m) continue;
                marked = true;
                var answer = Strip(m.Groups["text"].Value);
                if (!int.TryParse(m.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || !byN.TryGetValue(n, out var question))
                    notRead.Add(new JsonObject { ["comment"] = id, ["author"] = author, ["line"] = line.Trim(), ["why"] = $"there is no question {m.Groups["n"].Value} (the questions are 1 to {byN.Count})" });
                else if (answer.Length == 0)
                    notRead.Add(new JsonObject { ["comment"] = id, ["author"] = author, ["line"] = line.Trim(), ["why"] = "nothing follows the `Answer N:`" });
                else if (Yes().IsMatch(answer)) said.Add(new Said(n, (string)question["proposed"]!, author, id, true));
                else said.Add(new Said(n, answer, author, id, false));
            }
            if (!marked && text.Trim().Length > 0) words.Add(new JsonObject { ["comment"] = id, ["author"] = author, ["text"] = text.Trim() });
        }

        // Each person's latest answer to a question replaces their earlier ones; people's latest answers must agree.
        var answers = new JsonArray();
        var differ = new JsonArray();
        var chosen = new Dictionary<int, Said>();
        foreach (var g in said.GroupBy(s => s.N).OrderBy(g => g.Key))
        {
            var latest = g.GroupBy(s => s.Author).Select(a => a.Last()).ToList();
            if (latest.Select(s => Normal(s.Words)).Distinct(StringComparer.Ordinal).Count() > 1)
            {
                differ.Add(new JsonObject
                {
                    ["n"] = g.Key,
                    ["answers"] = new JsonArray([.. latest.Select(s => (JsonNode)new JsonObject { ["author"] = s.Author, ["comment"] = s.Comment, ["answer"] = s.Words })]),
                });
                continue;
            }
            var pick = g.Last(s => latest.Contains(s));
            chosen[g.Key] = pick;
            answers.Add(new JsonObject { ["n"] = g.Key, ["answer"] = pick.Words, ["tookProposal"] = pick.TookProposal, ["author"] = pick.Author, ["comment"] = pick.Comment });
        }
        var open = byN.Keys.Where(n => !chosen.ContainsKey(n) && !differ.OfType<JsonObject>().Any(d => (int)d["n"]! == n)).Order().ToList();
        var result = new JsonObject
        {
            ["asked"] = asked, ["answers"] = answers, ["replies"] = words,
            ["open"] = new JsonArray([.. open.Select(n => (JsonNode)n)]),
        };
        if (notRead.Count > 0) result["notRead"] = notRead;
        if (differ.Count > 0)
        {
            result["state"] = "listed";
            result["differ"] = differ;
            result["summary"] = $"People's latest answers differ on question(s) {string.Join(", ", differ.Select(d => (int)d!["n"]!))}: settle it in Jira (each person's latest answer counts), then pull again. Nothing was taken.";
            return result;
        }
        if (answers.Count == 0 && words.Count == 0)
        {
            result["state"] = "waiting";
            result["summary"] = notRead.Count > 0 ? "No reply could be read: see `notRead`." : $"The questions are posted on {paths.Key}; no reply yet.";
            return result;
        }
        if (open.Count > 0 && words.Count == 0)
        {
            result["state"] = "open";
            result["summary"] = $"Question(s) {string.Join(", ", open)} have no answer yet (an `Answer N:` line, or a reply in your own words); the tests wait for every one.";
            return result;
        }
        result["state"] = "answered";
        result["hint"] = Hint(byN, chosen, words, open);
        result["summary"] = $"Answered in Jira ({answers.Count} `Answer N:` line(s){(words.Count > 0 ? $", {words.Count} reply(ies) in the person's own words" : "")}): `stangent feature tests {paths.Key}` writes the tests from them.";
        return result;
    }

    static string Normal(string s) => Regex.Replace(s.Trim().TrimEnd('.', '!').ToLowerInvariant(), @"\s+", " ");

    /// <summary>What the writer reads as the answers: each question's answer with who gave it where, then the replies in
    /// the person's own words, whole.</summary>
    static string Hint(Dictionary<int, JsonObject> questions, Dictionary<int, Said> chosen, JsonArray words, List<int> open)
    {
        var sb = new StringBuilder("These answers come from the ticket's comments in Jira, after your questions were posted there (D471).\n\n");
        foreach (var (n, s) in chosen.OrderBy(c => c.Key))
            sb.Append($"{n}. {(s.TookProposal ? $"Yes, your proposed answer: {s.Words}" : s.Words)} ({s.Author}, comment {s.Comment})\n");
        if (open.Count > 0) sb.Append($"\nNo `Answer N:` line for question(s) {string.Join(", ", open)}: the replies below may answer them.\n");
        if (words.Count > 0)
        {
            sb.Append("\nReplies in the person's own words:\n");
            foreach (var w in words.OfType<JsonObject>())
                sb.Append($"\n{w["author"]} (comment {w["comment"]}):\n\n").Append(string.Join("\n", ((string)w["text"]!).Split('\n').Select(l => "> " + l))).Append('\n');
        }
        return sb.ToString().TrimEnd() + "\n";
    }

    /// <summary>A comment's time after the post's, when both read as times; otherwise not after (the safe side).</summary>
    static bool Later(string? created, string postedAt) =>
        DateTimeOffset.TryParse(Offset(created), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var c)
        && DateTimeOffset.TryParse(Offset(postedAt), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var p) && c > p;

    static string? Offset(string? t) => t is null ? null : Regex.Replace(t, @"([+-]\d{2})(\d{2})$", "$1:$2");
}
