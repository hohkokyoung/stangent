using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Flows;
using Stangent.Spec.Fsd;
using Stangent.Spec.Tests;

namespace Stangent.Spec.Groups;

/// <summary>
/// D762: the PM's ruling on a whole feature the FSD says nothing about ("The app has Email settings. Should the FSD say so?"), or on
/// one behaviour the review never listed. The question itself is never saved: a feature with no answer is one, every time the features
/// are worked out. The answer is an undocumented entry of <c>rulings.yaml</c> keyed <c>feature:&lt;id&gt;</c> or <c>flow:&lt;id&gt;</c>, with no
/// review run behind it, so who answered comes from git as for every ruling. Its other answer, a sentence in the FSD, is
/// <see cref="FsdWrite.Place"/>'s.
/// </summary>
public static class OwnRulings
{
    public const string Feature = "feature:", Behaviour = "flow:";
    /// <summary>How many of a feature's code lines its entry cites: enough for a ticket and for git to see its code change.</summary>
    const int MaxEvidence = 40;

    /// <summary>An entry a person made, not a review: no run "not finding it again" says anything.</summary>
    public static bool IsOwn(RulingEntry e) => e.IsUndocumented && e.Runs.Count == 0 && e.Jira is null && e.KeyLink is { } k
        && (k.StartsWith(Feature, StringComparison.Ordinal) || k.StartsWith(Behaviour, StringComparison.Ordinal));

    /// <summary>The entry a target is answered on when it has none yet, with its link, code lines and one line saying what it is.</summary>
    public static RulingEntry New(string root, string target)
    {
        var links = new TruthLinks(root, null);
        if (target.StartsWith(Behaviour, StringComparison.Ordinal))
        {
            var id = target[Behaviour.Length..];
            var link = links.ToBehaviour(id) ?? throw new StangentException("no_behaviour", $"There's no behaviour {id} in specs/flows/: rebuild the flows, or reload the page.", ExitCodes.NotFound);
            return new RulingEntry { State = "undocumented", KeyLink = link.Key, Link = link, Evidence = StartOf(root, id) is { } at ? [at] : [], Notes = [$"The FSD doesn't say what “{link.Title}” does."] };
        }
        if (!target.StartsWith(Feature, StringComparison.Ordinal)) throw new StangentException("usage", $"'{target}' isn't feature:<id> or flow:<id>.", ExitCodes.Usage);
        var map = TestPages.Load(root);
        var groups = map.Features;
        var feature = groups.Groups.FirstOrDefault(g => g.Section is null && g.Id == target[Feature.Length..])
            ?? throw new StangentException("no_feature", $"The app has no feature {target[Feature.Length..]} that the FSD leaves out: reload the page (`stangent groups` lists them).", ExitCodes.NotFound);
        var flows = map.Areas.SelectMany(a => a.Flows).ToDictionary(f => f.Id, StringComparer.Ordinal);
        var its = groups.In(feature.Id).Select(id => flows[id]).OrderBy(f => f.FlowKind == "screen-opens" ? 0 : 1).ThenBy(f => f.Id, StringComparer.Ordinal).ToList();
        var tab = map.AllTabs.FirstOrDefault(t => t.Key == feature.Id);
        var to = (tab is null ? its.Where(f => f.FlowKind == "screen-opens").Select(f => links.ToScreen(f.Point ?? "")).FirstOrDefault(l => l is not null) : links.ToScreen(tab.Key[..tab.Key.LastIndexOf('#')]))
            ?? its.Select(f => links.ToBehaviour(f.Id)).FirstOrDefault(l => l is not null)
            ?? throw new StangentException("no_feature", $"Nothing of “{feature.Title}” is left in the app's code: rebuild the flows, or reload the page.", ExitCodes.NotFound);
        var lines = its.SelectMany(f => f.Starts ?? []).Concat(map.Rulings.Where(r => groups.Rulings.TryGetValue(r.Key, out var p) && p.Group?.Id == feature.Id).SelectMany(r => r.Evidence));
        return new RulingEntry
        {
            State = "undocumented", KeyLink = target, Link = to, Evidence = [.. lines.Distinct(StringComparer.Ordinal).Take(MaxEvidence)],
            PageAddress = tab is null ? null : tab.Key[tab.Key.LastIndexOf('#')..], PageTitle = tab?.Title,
            Notes = [$"The app has “{feature.Title}”{(feature.Screen is { } s ? $" in {s}{(feature.Menu is { } m ? $", under {m}" : "")}" : "")}. The FSD says nothing about it."],
        };
    }

    static string? StartOf(string root, string flow) =>
        (Pages.PageRun.LoadJson(Path.Combine(root, FlowFiles.IndexFile)) as JsonObject)?["flows"]?.AsArray().FirstOrDefault(f => (string?)f!["id"] == flow) is { } row
            ? (string?)FlowFiles.Load(root, (string)row["file"]!)?["start"]?["at"] : null;

    /// <summary>The target's entry, wherever it sits, not written into the FSD yet; null when nobody answered and no review listed it.</summary>
    public static (RulingSection? Section, RulingEntry Entry)? Find(RulingsFile file, string target) =>
        file.WithSections.Where(x => x.Entry.IsUndocumented && x.Entry.WrittenFrom is null && x.Entry.KeyLink == target).Select(x => ((RulingSection?, RulingEntry)?)x).FirstOrDefault();

    /// <summary>An answer taken back leaves no entry that only the answer made: left empty, it would ask the PM what nobody asked. One with a
    /// note is kept, for the note. Both ways to undo go through here, by its target (<see cref="Apply"/>) and by its number (<see cref="PmAnswers"/>).</summary>
    public static void TakenBack(RulingsFile file, RulingSection? section, RulingEntry entry)
    {
        if (!IsOwn(entry) || entry.PmNote is not null) return;
        if (section is not null) section.Entries.Remove(entry); else file.Undocumented.Remove(entry);
    }

    /// <summary><c>fsd rule-on &lt;doc&gt; feature:&lt;id&gt; remove|clear</c>. Nothing is committed and the truth map isn't rebuilt.</summary>
    public static JsonObject Apply(StangentRepo repo, string doc, string target, string? answer)
    {
        var root = repo.Root;
        var ruling = answer?.Trim().ToLowerInvariant() switch
        {
            "remove" => "remove", "clear" => null,
            _ => throw new StangentException("bad_answer", "Answer `remove` (take it out of the app) or `clear`. To say it in the FSD: `fsd write --section S-0012 --flow … --words \"…\"`.", ExitCodes.Usage),
        };
        var path = Rulings.PathFor(root, doc);
        if (!File.Exists(path)) throw new StangentException("no_rulings", $"{doc} has no rulings.yaml: run `stangent fsd rulings {doc}` first.", ExitCodes.NotFound);
        var yaml = File.ReadAllText(path);
        var (file, parse) = Rulings.Parse(yaml);
        var problems = TruthMap.Problems(file, parse);
        if (problems.Count > 0) throw new StangentException("invalid_rulings", "rulings.yaml needs fixing before an answer is written (nothing was written).", ExitCodes.Failed, problems);
        var found = Find(file, target);
        var entry = found?.Entry;
        if (entry is null)
        {
            if (ruling is null) throw new StangentException("bad_answer", "There is no answer to take back.", ExitCodes.Usage);
            entry = New(root, target);
            file.Undocumented.Add(entry);
        }
        if (ruling is null) TakenBack(file, found?.Section, entry);
        (entry.Ruling, entry.RulingRaw, entry.Statement, entry.Flagged, entry.Jira) = (ruling, null, null, null, null);
        entry.New = false;
        FsdWrite.CheckWritable(file);
        PmAnswers.Save(path, yaml, file);
        var said = ruling is null ? "cleared: not answered" : TruthMap.RulingWords(ruling);
        return new JsonObject
        {
            ["doc"] = doc, ["on"] = target, ["ruling"] = ruling, ["item"] = entry.Notes.FirstOrDefault(), ["committed"] = false,
            ["summary"] = $"{entry.Notes.FirstOrDefault() ?? target} {char.ToUpperInvariant(said[0])}{said[1..]}.",
            ["next"] = $"`stangent fsd rulings-check {doc}` rebuilds the truth map, and a commit makes the answer count.",
        };
    }
}
