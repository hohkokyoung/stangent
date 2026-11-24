using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Spec.Pages;
using Stangent.Tickets.Proof;

namespace Stangent.Tickets.Fix;

/// <summary>
/// D447 (c): the fixer's way out for a wrong test. A failing test means the code is wrong until the test is shown wrong
/// against the ticket or the FSD and a person confirms it; an agent may claim a test is wrong, never act on the claim.
/// The fixer answers with no edits and a <c>testWrong</c>: the test, its line, why, and a word-for-word quote saying
/// what's right. Code checks the claim's form, never whether it's right: no edits in the worktree, the test one this
/// round must turn green (the proof's, or the current slice's acceptance test), the line in that test's file, the quote
/// word for word (as check 1 does). A claim that passes stops the ticket <c>test-disputed</c> with nothing kept; only a
/// person judges it and changes the test.
/// </summary>
public static partial class FixLoop
{
    /// <summary>Check 1 for a <c>testWrong</c> answer. <c>Disputed</c> is the claim as code checked it, or null when
    /// the check failed.</summary>
    static (CheckResult Check, JsonObject? Disputed) CheckTestWrong(StangentRepo repo, FixPaths paths, JsonObject state, string output, JsonObject plan)
    {
        var schema = SchemaRegistry.Embedded.ValidateDeep(OutputSchema, plan.ToJsonString());
        if (schema.Count > 0) return (new("plan", "failed", $"the answer doesn't match {OutputSchema}: {schema[0]}", string.Join('\n', schema)), null);
        var claim = plan["testWrong"]!.AsObject();
        var errors = new List<string>();
        if (plan["changes"] is JsonArray { Count: > 0 }) errors.Add("testWrong: a test-wrong answer makes no change, so `changes` is empty");
        if (plan.ContainsKey("gaveUp")) errors.Add("testWrong: one answer only, a test-wrong claim or gaveUp, not both");
        var edited = Edited(paths, state);
        if (edited.Count > 0)
            errors.Add($"testWrong: the worktree has edits ({string.Join(", ", edited.Take(5))}{(edited.Count > 5 ? ", …" : "")}); a test-wrong answer keeps none, so undo them first");

        var name = (string)claim["test"]!;
        var mine = CurrentTests(state);
        var test = mine.FirstOrDefault(t => BugProof.SameTest(name, t.Name) || BugProof.SameTest(t.Name, name));
        string? lineText = null;
        var line = (int)claim["line"]!;
        if (test is null)
        {
            var what = IsFeature(state) ? $"one of slice {state["slice"]}'s acceptance tests ({string.Join(", ", mine.Select(t => $"`{t.Name}`"))})" : $"the proof's test `{state["testName"]}`";
            errors.Add($"testWrong.test: `{name}` isn't {what}; only a test this round must turn green can be disputed");
        }
        else
        {
            var path = Path.Combine(WorktreeRoot(paths, state), test.File);
            var lines = File.Exists(path) ? File.ReadAllLines(path) : [];
            if (line > lines.Length) errors.Add($"testWrong.line: `{test.File}` has {lines.Length} line(s), so there's no line {line}");
            else if (lines[line - 1].Trim().Length == 0) errors.Add($"testWrong.line: line {line} of `{test.File}` is blank; give the line that's wrong (its assertion or expected value)");
            else lineText = lines[line - 1].Trim();
        }

        var kind = (string)claim["kind"]!;
        if (kind == "ticket" && claim.ContainsKey("section")) errors.Add("testWrong: a ticket quote takes no section");
        var bundle = (string?)state["context"] == "bundle" ? TicketBundle.LoadOrFail(repo.Root, paths.Key) : null;
        if (QuoteError(claim, kind, TicketText.From(TicketPull.LoadOrFail(repo.Root, paths.Key)).Quotable, bundle) is { } bad) errors.Add($"testWrong: {bad}");

        if (errors.Count > 0)
            return (new("plan", "failed", $"the test-wrong claim has {errors.Count} problem(s): {errors[0]}", string.Join('\n', errors)), null);
        var disputed = new JsonObject
        {
            ["test"] = test!.Name, ["file"] = test.File, ["line"] = line, ["lineText"] = lineText, ["why"] = (string)claim["why"]!,
            ["kind"] = kind, ["quote"] = (string)claim["quote"]!, ["section"] = (string?)claim["section"],
        };
        return (new("plan", "passed", $"the test-wrong claim checks out by code: `{test.File}:{line}` is in the test, the quote is word for word (whether the test is wrong is a person's call)",
            $"{test.File}:{line}  {lineText}\nwhy: {claim["why"]}\n{Source(disputed)}: \"{claim["quote"]}\""), disputed);
    }

    static string Source(JsonObject disputed) => (string)disputed["kind"]! == "fsd" ? $"FSD section {disputed["section"]}" : "the ticket";

    /// <summary>The stop's detail for a disputed test.</summary>
    static string Disputed(JsonObject d) =>
        $"the fixer says the test `{d["test"]}` is wrong at `{d["file"]}:{d["line"]}`: {((string)d["why"]!).TrimEnd('.')}; it quotes {Source(d)}: \"{d["quote"]}\". "
        + "Code checked the claim's form, not whether it's right: a person confirms it and changes the test, never an agent (D447)";
}
