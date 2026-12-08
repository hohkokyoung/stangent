using System.Numerics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Graph;

namespace Stangent.Tickets.Release;

/// <summary>
/// <c>stangent release plan</c>, Phase 7b layer 1 (D615, D620, D621, D627): which commits each ticket brings from the source,
/// what the target already holds by change, the dependency check on the code map, the migrations the target lacks, the
/// changes on the target the source lacks, and what couldn't be placed. Reads only: nothing in the repo changes.
/// </summary>
public static partial class ReleasePlan
{
    /// <summary>A merge request as the code host gives it (layer 3, D613's <c>code-host</c>): its title and branch may name
    /// tickets, and it lists the commits it brought. Layer 1 has none and says so.</summary>
    public sealed record MergeRequest(string Id, string Title, string Branch, IReadOnlyList<string> Commits);

    /// <summary>A ticket's title from Jira, or why there is none.</summary>
    public sealed record Title(string? Text, string? Note);

    public sealed record Options(
        IReadOnlyList<string> Keys, string Source, string Target,
        Func<string, Title>? Titles = null,
        IReadOnlyList<MergeRequest>? MergeRequests = null,
        IReadOnlyList<string>? Projects = null,
        string? MergeRequestsNote = null);

    public static JsonObject Run(StangentRepo repo, CodeGraph? graph, Options options)
    {
        var root = repo.Root;
        var keys = options.Keys.Select(TicketKeys.Check).Distinct(StringComparer.Ordinal).ToList();
        if (keys.Count == 0) throw new StangentException("usage", "Give at least one ticket key: stangent release plan PROJ-12 --source dev --to uat.", ExitCodes.Usage);
        var source = ReleaseGit.Resolve(root, options.Source, "--source");
        var target = ReleaseGit.Resolve(root, options.Target, "--to");
        var parser = new ReleaseKeys(keys.Select(ReleaseKeys.Project).Concat(options.Projects ?? []).Concat(repo.Config.Tickets.Projects));
        var release = keys.ToHashSet(StringComparer.Ordinal);

        var all = ReleaseGit.Commits(root, target, source);
        var sourceSide = ReleaseGit.OneSide(root, target, source, right: true);
        var targetSide = ReleaseGit.OneSide(root, target, source, right: false);
        var order = sourceSide.Select((c, i) => (c.Sha, i)).ToDictionary(c => c.Sha, c => c.i, StringComparer.Ordinal);

        // D615 (1): keys from each commit's own message, from the branch a merge names, and from an MR's title or branch.
        var named = new Dictionary<string, List<(string Key, string Via)>>(StringComparer.Ordinal);
        void Name(string sha, string key, string via)
        {
            if (!order.ContainsKey(sha)) return;
            if (!named.TryGetValue(sha, out var list)) named[sha] = list = [];
            if (!list.Any(k => k.Key == key)) list.Add((key, via));
        }
        foreach (var (sha, _) in sourceSide)
            if (all.TryGetValue(sha, out var c))
                foreach (var k in parser.In(c.Message)) Name(sha, k, "message");
        foreach (var merge in all.Values.Where(c => c.IsMerge).OrderBy(c => c.Sha, StringComparer.Ordinal))
        {
            var (mergeKeys, where) = parser.InMerge(merge.Message, options.Source);
            if (mergeKeys.Count == 0) continue;
            foreach (var brought in ReleaseGit.Brought(root, merge.Sha))
                foreach (var k in mergeKeys) Name(brought, k, $"merge {merge.Short}, {where}");
        }
        foreach (var mr in options.MergeRequests ?? [])
            foreach (var k in parser.In(mr.Title).Concat(parser.In(mr.Branch)).Distinct(StringComparer.Ordinal))
                foreach (var sha in mr.Commits) Name(sha, k, $"MR {mr.Id}");

        List<string> KeysOf(string sha) => named.TryGetValue(sha, out var l) ? [.. l.Select(k => k.Key)] : [];

        // D615 (3): the change already on the target under another id, named.
        var onTargetAs = Equivalents(root, target, source, sourceSide.Where(c => c.Equivalent).Select(c => c.Sha));

        JsonObject Commit(string sha, bool withVia = false)
        {
            var c = all[sha];
            var o = new JsonObject { ["commit"] = sha, ["short"] = c.Short, ["subject"] = c.Subject };
            if (withVia && named.TryGetValue(sha, out var l))
                o["foundBy"] = new JsonArray([.. l.Select(k => (JsonNode)new JsonObject { ["key"] = k.Key, ["via"] = k.Via })]);
            return o;
        }

        // The tickets, each with its own commits in the source's order (D615 (2)).
        var picked = new List<string>();
        var tickets = new JsonArray();
        var keysNotFound = new JsonArray();
        var partShipped = new JsonArray();
        var commitsByTicket = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            var mine = sourceSide.Where(c => KeysOf(c.Sha).Contains(key)).ToList();
            var toPick = mine.Where(c => !c.Equivalent).Select(c => c.Sha).ToList();
            var there = mine.Where(c => c.Equivalent).Select(c => c.Sha).ToList();
            commitsByTicket[key] = toPick;
            picked.AddRange(toPick.Where(s => !picked.Contains(s)));
            var title = options.Titles?.Invoke(key) ?? new Title(null, "ticket titles weren't read");
            var t = new JsonObject
            {
                ["key"] = key, ["title"] = title.Text, ["titleNote"] = title.Note,
                ["commits"] = new JsonArray([.. toPick.Select(s =>
                {
                    var o = Commit(s, withVia: true);
                    var others = KeysOf(s).Where(k => k != key).ToList();
                    if (others.Count > 0) o["alsoNames"] = new JsonArray([.. others.Select(k => (JsonNode)k)]);
                    return (JsonNode)o;
                })]),
                ["alreadyOnTarget"] = new JsonArray([.. there.Select(s =>
                {
                    var o = Commit(s);
                    o["onTargetAs"] = onTargetAs.GetValueOrDefault(s);
                    return (JsonNode)o;
                })]),
            };
            // The target's own history too (D615 (4)): a commit that reached it by a merge, or squashed so no patch id matches.
            var inTarget = ReleaseGit.Find(root, target, key);
            if (inTarget is not null)
                t["onTargetIn"] = new JsonObject { ["commit"] = inTarget.Sha, ["short"] = inTarget.Short, ["subject"] = inTarget.Subject };
            if (mine.Count == 0)
            {
                t["status"] = inTarget is null ? "notFound" : "onTarget";
                if (inTarget is null) keysNotFound.Add(key);
            }
            else if (toPick.Count == 0) t["status"] = "onTarget";
            else if (there.Count > 0 || inTarget is not null)
            {
                t["status"] = "partShipped";
                partShipped.Add(new JsonObject
                {
                    ["key"] = key,
                    ["onTarget"] = new JsonArray([.. there.Select(s => (JsonNode)all[s].Short)
                        .Concat(inTarget is not null && !there.Any() ? [(JsonNode)inTarget.Short] : [])]),
                    ["toPick"] = new JsonArray([.. toPick.Select(s => (JsonNode)all[s].Short)]),
                });
            }
            else t["status"] = "ready";
            tickets.Add(t);
        }
        picked.Sort((a, b) => order[a].CompareTo(order[b]));

        // Everything else on the source the target lacks: other tickets' work, and commits naming none.
        var rest = sourceSide.Where(c => !c.Equivalent && !picked.Contains(c.Sha)).Select(c => c.Sha).ToList();
        var leftOut = rest.SelectMany(s => KeysOf(s).Select(k => (Key: k, Sha: s))).GroupBy(x => x.Key)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new ReleaseDeps.LeftOut(g.Key, g.Key, [.. g.Select(x => x.Sha)])).ToList();
        var noTicket = rest.Where(s => KeysOf(s).Count == 0).ToList();
        var groups = leftOut.Concat(noTicket.Select(s => new ReleaseDeps.LeftOut($"commit {all[s].Short}", null, [s]))).ToList();

        var files = ReleaseGit.Files(root, $"{target}..{source}");
        var otherTickets = new JsonArray([.. picked.Where(s => KeysOf(s).Any(k => !release.Contains(k))).Select(s =>
        {
            var o = Commit(s);
            o["tickets"] = new JsonArray([.. KeysOf(s).Where(release.Contains).Select(k => (JsonNode)k)]);
            o["others"] = new JsonArray([.. KeysOf(s).Where(k => !release.Contains(k)).Select(k => (JsonNode)k)]);
            return (JsonNode)o;
        })]);

        var plan = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["source"] = new JsonObject { ["ref"] = options.Source, ["commit"] = source },
            ["target"] = new JsonObject { ["ref"] = options.Target, ["commit"] = target },
            ["keys"] = new JsonArray([.. keys.Select(k => (JsonNode)k)]),
            ["tickets"] = tickets,
            ["picked"] = new JsonArray([.. picked.Select(s =>
            {
                var o = Commit(s);
                o["tickets"] = new JsonArray([.. KeysOf(s).Where(release.Contains).Select(k => (JsonNode)k)]);
                return (JsonNode)o;
            })]),
            ["skipped"] = new JsonArray([.. sourceSide.Where(c => c.Equivalent && KeysOf(c.Sha).Any(release.Contains)).Select(c =>
            {
                var o = Commit(c.Sha);
                o["tickets"] = new JsonArray([.. KeysOf(c.Sha).Where(release.Contains).Select(k => (JsonNode)k)]);
                o["onTargetAs"] = onTargetAs.GetValueOrDefault(c.Sha);
                return (JsonNode)o;
            })]),
            ["leftOut"] = new JsonArray([.. leftOut.Select(g => (JsonNode)new JsonObject
            {
                ["key"] = g.Key, ["commits"] = new JsonArray([.. g.Commits.Select(s => (JsonNode)Commit(s))]),
            })]),
            ["shared"] = new JsonArray([.. sourceSide.Where(c => KeysOf(c.Sha).Count > 1).Select(c =>
            {
                var o = Commit(c.Sha);
                o["tickets"] = new JsonArray([.. KeysOf(c.Sha).Select(k => (JsonNode)k)]);
                o["inRelease"] = new JsonArray([.. KeysOf(c.Sha).Where(release.Contains).Select(k => (JsonNode)k)]);
                o["alreadyOnTarget"] = c.Equivalent;
                return (JsonNode)o;
            })]),
            ["migrations"] = Migrations(all, sourceSide, files, KeysOf, release),
            ["dependencies"] = graph is null
                ? new JsonObject { ["skipped"] = "no code map", ["findings"] = new JsonArray(), ["blindSpots"] = new JsonArray([.. ReleaseDeps.BlindSpots.Select(b => (JsonNode)b)]) }
                : ReleaseDeps.Check(new ReleaseDeps.Input(root, source, target, graph, commitsByTicket, groups, files, all)),
            ["targetOnly"] = TargetOnly(root, target, source, targetSide, parser),
            ["unplaced"] = new JsonObject
            {
                ["keysNotFound"] = keysNotFound,
                ["otherTickets"] = otherTickets,
                ["partShipped"] = partShipped,
                ["noTicket"] = new JsonArray([.. noTicket.Select(s => (JsonNode)Commit(s))]),
                // D111: a merge that fixed a conflict holds changes of its own, and merges are never picked.
                ["mergesWithOwnChanges"] = new JsonArray([.. all.Values.Where(c => c.IsMerge && ReleaseGit.HasOwnChanges(root, c.Sha))
                    .OrderBy(c => c.Sha, StringComparer.Ordinal).Select(c => (JsonNode)Commit(c.Sha))]),
            },
            ["mergeRequests"] = options.MergeRequests is null ? $"not read: {options.MergeRequestsNote ?? "no code host given"}" : $"{options.MergeRequests.Count} read",
        };
        plan["summary"] = Summary(plan);
        return plan;
    }

    /// <summary>Source commit → the target commit holding the same change (stable patch ids).</summary>
    static Dictionary<string, string?> Equivalents(string root, string target, string source, IEnumerable<string> equivalent)
    {
        var wanted = equivalent.ToList();
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (wanted.Count == 0) return result;
        var onTarget = ReleaseGit.PatchIds(root, $"{source}..{target}");
        var onSource = ReleaseGit.PatchIds(root, $"{target}..{source}");
        var idOf = onSource.SelectMany(p => p.Value.Select(c => (c, p.Key))).ToDictionary(x => x.c, x => x.Key, StringComparer.Ordinal);
        foreach (var c in wanted)
            result[c] = idOf.TryGetValue(c, out var id) && onTarget.TryGetValue(id, out var there) ? there[0] : null;
        return result;
    }

    /// <summary>D621: the target's own changes the source lacks, by change (a hotfix on prod, a conflict fixed on a release branch).</summary>
    static JsonArray TargetOnly(string root, string target, string source, List<(string Sha, bool Equivalent)> targetSide, ReleaseKeys parser)
    {
        var own = targetSide.Where(c => !c.Equivalent).Select(c => c.Sha).ToHashSet(StringComparer.Ordinal);
        if (own.Count == 0) return [];
        var commits = ReleaseGit.Commits(root, source, target);
        return new JsonArray([.. targetSide.Where(c => own.Contains(c.Sha) && commits.ContainsKey(c.Sha)).Select(c =>
        {
            var rc = commits[c.Sha];
            return (JsonNode)new JsonObject
            {
                ["commit"] = rc.Sha, ["short"] = rc.Short, ["subject"] = rc.Subject,
                ["tickets"] = new JsonArray([.. parser.In(rc.Message).Select(k => (JsonNode)k)]),
            };
        })]);
    }

    /// <summary>
    /// D620 (2): migrations, by file: a file added under a folder whose name says migration (<c>Migration/</c>,
    /// <c>Migrations/</c>, <c>db/migrate/</c>) whose name starts with its number (<c>205_add_tags.cs</c>,
    /// <c>20240101120000_Init.cs</c>, Flyway's <c>V12__x.sql</c>). Every one on the source the target lacks, in number order,
    /// and each released one numbered after one left out.
    /// </summary>
    static JsonObject Migrations(Dictionary<string, ReleaseCommit> all, List<(string Sha, bool Equivalent)> sourceSide,
        Dictionary<string, List<ReleaseGit.FileChange>> files, Func<string, List<string>> keysOf, HashSet<string> release)
    {
        var found = new List<(BigInteger Number, string File, string Sha, string In, List<string> Keys)>();
        foreach (var (sha, equivalent) in sourceSide)
        {
            if (equivalent || !files.TryGetValue(sha, out var changes)) continue;
            foreach (var f in changes.Where(f => f.Status == "A"))
                if (MigrationNumber(f.Path) is { } n)
                {
                    var keys = keysOf(sha);
                    var inRelease = keys.Any(release.Contains) ? "released" : keys.Count > 0 ? "leftOut" : "noTicket";
                    found.Add((n, f.Path, sha, inRelease, keys));
                }
        }
        var byNumber = found.GroupBy(m => m.Number).OrderBy(g => g.Key).ToList();
        var missing = new JsonArray([.. byNumber.Select(g => (JsonNode)new JsonObject
        {
            ["number"] = g.Key.ToString(),
            ["files"] = new JsonArray([.. g.Select(m => (JsonNode)m.File).Distinct().Order()]),
            ["commit"] = g.First().Sha, ["short"] = all[g.First().Sha].Short,
            ["tickets"] = new JsonArray([.. g.First().Keys.Select(k => (JsonNode)k)]),
            ["in"] = g.Any(m => m.In == "released") ? "released" : g.First().In,
        })]);
        var outOfOrder = new JsonArray();
        foreach (var released in byNumber.Where(g => g.Any(m => m.In == "released")))
        {
            var before = byNumber.Where(g => g.Key < released.Key && g.All(m => m.In != "released")).ToList();
            if (before.Count == 0) continue;
            var r = released.First();
            outOfOrder.Add(new JsonObject
            {
                ["number"] = released.Key.ToString(), ["file"] = r.File, ["tickets"] = new JsonArray([.. r.Keys.Where(release.Contains).Select(k => (JsonNode)k)]),
                ["after"] = new JsonArray([.. before.Select(b => (JsonNode)new JsonObject
                {
                    ["number"] = b.Key.ToString(), ["file"] = b.First().File, ["short"] = all[b.First().Sha].Short,
                    ["needs"] = b.First().Keys.Count > 0 ? b.First().Keys[0] : $"commit {all[b.First().Sha].Short}",
                })]),
                ["what"] = $"Migration {released.Key} goes out while {string.Join(", ", before.Select(b => b.Key))} (left out) would run later, out of number order.",
            });
        }
        return new JsonObject { ["missing"] = missing, ["outOfOrder"] = outOfOrder };
    }

    /// <summary>The number a migration file's name starts with, when its folder says it is one; else null.</summary>
    public static BigInteger? MigrationNumber(string path)
    {
        var parts = path.Split('/');
        if (parts.Length < 2 || !parts[..^1].Any(p => MigrationFolder().IsMatch(p))) return null;
        return MigrationFile().Match(parts[^1]) is { Success: true } m ? BigInteger.Parse(m.Groups[1].Value) : null;
    }

    [GeneratedRegex(@"(?i)^(migrations?|migrate|db_?migrations?)$")]
    private static partial Regex MigrationFolder();

    [GeneratedRegex(@"^[Vv]?(\d+)(?:[._\-]|__)")]
    private static partial Regex MigrationFile();

    static string Summary(JsonObject plan)
    {
        var tickets = plan["tickets"]!.AsArray();
        var deps = plan["dependencies"]!;
        var unplaced = plan["unplaced"]!;
        var doubtful = unplaced["keysNotFound"]!.AsArray().Count + unplaced["otherTickets"]!.AsArray().Count + unplaced["partShipped"]!.AsArray().Count + unplaced["mergesWithOwnChanges"]!.AsArray().Count;
        return $"{tickets.Count} ticket(s), {plan["picked"]!.AsArray().Count} commit(s) to pick, {plan["skipped"]!.AsArray().Count} already on the target; " +
            $"{deps["findings"]!.AsArray().Count} dependency finding(s) ({(int?)deps["added"] ?? 0} added, {(int?)deps["changed"] ?? 0} changed); " +
            $"{plan["migrations"]!["outOfOrder"]!.AsArray().Count} migration(s) out of order; {plan["targetOnly"]!.AsArray().Count} change(s) on the target the source lacks; " +
            $"{doubtful} doubtful, {unplaced["noTicket"]!.AsArray().Count} commit(s) naming no ticket.";
    }
}
