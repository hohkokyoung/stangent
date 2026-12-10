using System.Globalization;
using System.Text.Json.Nodes;
using Stangent.Core;

namespace Stangent.Tickets.Release;

/// <summary>
/// Phase 7b layer 3 (D613, D618, D623, D625, D637): <c>stangent release open</c> pushes a built release branch and opens or
/// edits its one MR, the record going to the standing records MR; <c>stangent release status</c> reads each open release's MR
/// and the checks on its merge commit back into its record. Stangent never merges and never deploys (D577).
/// </summary>
public static class ReleaseHost
{
    /// <param name="Branch">The built release branch; the one build open when null.</param>
    /// <param name="To">The MR's target; the build's when null. With shared branches, prod on a branch built for uat is the
    /// promotion (D617): the same tested branch, an MR into prod.</param>
    public sealed record OpenOptions(string? Branch = null, string? To = null);

    /// <param name="Branch">Only this release's records, read again even when final (a pipeline re-run); every unfinished one when null.</param>
    /// <param name="Push">Write the records to <c>stangent/releases</c> and its MR; without it nothing leaves the machine.</param>
    /// <param name="Wait">Read again every 30 s while a deploy is running, up to this long.</param>
    public sealed record StatusOptions(string? Branch = null, bool Push = false, TimeSpan Wait = default);

    static readonly TimeSpan Poll = TimeSpan.FromSeconds(30);

    public static JsonObject Open(StangentRepo repo, ICodeHost host, OpenOptions o, TimeProvider time)
    {
        var root = repo.Root;
        var state = ReleaseBuild.Load(root, o.Branch ?? Built(root));
        if ((string)state["state"]! != "built")
            throw new StangentException("not_built", $"{state["branch"]} isn't built yet ({state["state"]}): carry it on with `stangent release continue` first.", ExitCodes.Usage);
        var branch = (string)state["branch"]!;
        var head = (string)state["head"]!;
        var buildTarget = (string)state["target"]!["ref"]!;
        var to = o.To ?? buildTarget;
        var src = ReleaseRecords.Fetch(root, host);
        var now = Stamp(time);

        string? localPath = null;
        JsonObject record;
        string? earlierPath = null;
        if (to != buildTarget)
        {
            var prod = repo.Config.Release.Prod;
            if ((string?)state["mode"] != "shared" || (string)state["kind"]! != "release" || to != prod)
                throw new StangentException("usage", $"--to {to} differs from the build's target {buildTarget}: only a shared release branch goes on to prod " +
                    $"(release.prod, {prod}) as it is (D617). With separate branches, build prod's own: `stangent release build --promote {branch} --to {prod}`.", ExitCodes.Usage);
            var (testedPath, tested) = ReleaseRecords.Find(root, src.At, branch, buildTarget)
                ?? throw new StangentException("not_opened", $"{branch}'s release into {buildTarget} isn't on {ReleaseRecords.Branch}: open it first (`stangent release open --branch {branch}`).", ExitCodes.Usage);
            if ((string)tested["branch"]!["head"]! != head)
                throw new StangentException("record_stale", $"{branch} has moved since {buildTarget} tested it: prod gets only what was tested (D617).", ExitCodes.Failed);
            // Prod follows uat: its MR must have been merged (fresh check). The deploy's result is shown in the check, not required.
            var testedMr = host.Read((int)tested["mr"]!["number"]!);
            if (testedMr.State != "merged")
                throw new StangentException("not_merged", $"{branch}'s MR into {buildTarget} (!{testedMr.Number}) is {testedMr.State}: prod gets a release once {buildTarget} has it.", ExitCodes.Usage);
            var fetched = ReleaseGit.Exec(root, ["fetch", "-q", "origin", $"+refs/heads/{to}:refs/remotes/origin/{to}"]);
            if (fetched.Code != 0) throw new StangentException("git_failed", $"git fetch origin {to} failed: {fetched.Err.Trim()}", ExitCodes.Failed);
            record = Promotion(root, tested, testedPath, to, branch, head);
            (earlierPath, var earlier) = ReleaseRecords.Find(root, src.At, branch, to) is { } f ? f : (null, null);
            Keep(record, earlier);
        }
        else
        {
            localPath = (string?)state["record"] is { } p && File.Exists(Path.Combine(root, p)) ? p : null;
            var onRecords = ReleaseRecords.Find(root, src.At, branch, to);
            earlierPath = onRecords?.Path;
            record = localPath is not null ? JsonNode.Parse(File.ReadAllText(Path.Combine(root, localPath)))!.AsObject()
                : onRecords?.Record.DeepClone().AsObject()
                ?? throw new StangentException("not_found", $"No record of {branch} in the checkout or on {ReleaseRecords.Branch}: build it again.", ExitCodes.NotFound);
            if ((string)record["branch"]!["head"]! != head)
                throw new StangentException("record_stale", $"{branch}'s record is of {ReleaseBuild.Short((string)record["branch"]!["head"]!)}, the branch is at {ReleaseBuild.Short(head)}: build it again.", ExitCodes.Failed);
            Keep(record, onRecords?.Record);
        }

        // Everything that can refuse comes before the push (fresh check): a merged MR (the release went out), and, for a shared
        // branch, another target's MR still open on the head that was tested (prod would carry what uat never tested).
        var title = (string)record["mr"]!["title"]!;
        var text = CodeHosts.Body(branch, to, (string)record["mr"]!["description"]!);
        var found = host.Find(branch, to);
        CodeHosts.RefuseMerged(found, branch, to);
        var remoteHead = CodeHosts.RemoteHead(root, branch);
        // Pushing exactly the head another MR tested changes nothing it carries: a branch deleted when its MR merged (GitLab's
        // "Delete source branch", GitHub's auto-delete) is put back for the promotion (D643).
        if (remoteHead != head)
            foreach (var (otherPath, other) in ReleaseRecords.All(root, src.At).Where(r => (string?)r.Record["branch"]?["name"] == branch && (string?)r.Record["target"]?["ref"] != to
                && (string?)r.Record["branch"]?["head"] != head))
                if ((int?)other["mr"]?["number"] is { } n && host.Read(n) is { State: "open" or "merged" } otherMr)
                    throw new StangentException(otherMr.State == "merged" ? "already_merged" : "promotion_open",
                        $"{branch}'s MR into {other["target"]!["ref"]} (!{n}) is {otherMr.State} on {ReleaseBuild.Short((string)other["branch"]!["head"]!)} ({otherPath}): " +
                        $"pushing {ReleaseBuild.Short(head)} would change what it carries. Build the change on a new release branch.", ExitCodes.Usage);
        // GitHub won't reopen an MR whose branch was pushed over, so a closed one is reopened before the push; if it can't be,
        // a new one opens after (only one is ever open).
        MergeRequestInfo? live = found?.State == "open" ? found : null;
        if (found?.State == "closed")
            try { live = host.Edit(found.Number, title, found.Body, reopen: true); }
            catch (StangentException) { live = null; }

        // Push (D618): only this release/… branch, with a lease on where Stangent last left it.
        // The lease is on where Stangent last left it; a branch gone from origin holds nobody's work, so it is pushed only if
        // still absent.
        if (remoteHead != head) CodeHosts.Push(root, head, branch, remoteHead is null ? null : (string?)state["pushed"]);
        state["pushed"] = head;
        ReleaseBuild.Save(root, state);

        var (mr, how) = live is not null
            ? (host.Edit(live.Number, title, text, reopen: false), found!.State == "closed" ? "reopened" : "edited")
            : (host.Open(branch, to, title, text), found is null ? "opened" : "opened anew");
        record["mr"]!["number"] = mr.Number;
        record["mr"]!["url"] = mr.Url;
        record["mr"]!["state"] = mr.State;
        record["dates"]!["mrOpened"] ??= now;
        Check(record);

        var folder = to[(to.LastIndexOf('/') + 1)..];
        var path = $"specs/releases/{folder}/{state["date"]}-{mr.Number}.json";
        var files = ReleaseRecords.Files(path, record);
        if (earlierPath is not null && earlierPath != path)
            foreach (var old in new[] { earlierPath, Path.ChangeExtension(earlierPath, ".md").Replace('\\', '/') }) files[old] = null;
        var records = ReleaseRecords.Publish(root, host, src, files, $"Release record: {branch} into {to}, MR !{mr.Number}");

        // The uncommitted copy `release build` wrote is now on the records branch: removed, so pulling dev never clashes (D637 (4)).
        if (localPath is not null && Untracked(root, localPath))
            foreach (var f in new[] { localPath, Path.ChangeExtension(localPath, ".md") }) File.Delete(Path.Combine(root, f));
        state["record"] = path;
        state["mrs"] ??= new JsonObject();
        state["mrs"]![to] = mr.Number;
        ReleaseBuild.Save(root, state);

        var targetOnly = (string)state["kind"]! == "release" && to == buildTarget ? TargetOnly(root, state) : [];
        var source = (string)state["source"]!["ref"]!;
        var result = new JsonObject
        {
            ["branch"] = branch, ["target"] = to, ["pushed"] = head,
            ["mr"] = new JsonObject { ["number"] = mr.Number, ["url"] = mr.Url, ["state"] = how },
            ["record"] = path, ["records"] = records,
            ["targetOnly"] = new JsonArray([.. targetOnly]),
            ["backMerge"] = targetOnly.Count > 0 ? $"stangent release back-merge --from {to} --into {source}" : null,
        };
        result["summary"] = $"{branch} pushed at {ReleaseBuild.Short(head)}; MR !{mr.Number} into {to} {how} ({mr.Url}); the record is {path} on {ReleaseRecords.Branch}" +
            (records is null ? "." : $" (MR !{records["number"]} {records["state"]}).") +
            (targetOnly.Count > 0 ? $" {to} holds {targetOnly.Count} change(s) {source} lacks: bring them back with `{result["backMerge"]}` (D621)." : "") +
            " Stangent never merges: a person merges the MR, then `stangent release status` reads the deploy.";
        return result;
    }

    /// <summary>The one build that is built, when none is named; else the person names it.</summary>
    static string? Built(string root)
    {
        var dir = Path.Combine(root, ".stangent", "releases");
        var built = (Directory.Exists(dir) ? Directory.GetDirectories(dir) : []).Select(d => Path.Combine(d, "state.json")).Where(File.Exists)
            .Select(f => JsonNode.Parse(File.ReadAllText(f))!.AsObject()).Where(s => (string?)s["state"] == "built" && s["pushed"] is null).ToList();
        return built.Count == 1 ? (string)built[0]["branch"]! : built.Count == 0
            ? throw new StangentException("not_found", "No built release waits to be opened: name one with --branch.", ExitCodes.NotFound)
            : throw new StangentException("usage", $"{built.Count} built releases wait ({string.Join(", ", built.Select(s => s["branch"]))}): name one with --branch.", ExitCodes.Usage);
    }

    /// <summary>What an earlier copy of the record already knew: when its MR first opened, and anything read since.</summary>
    static void Keep(JsonObject record, JsonObject? earlier)
    {
        if (earlier is null) return;
        if ((string?)earlier["dates"]?["mrOpened"] is { } opened) record["dates"]!["mrOpened"] = opened;
        if ((string?)earlier["dates"]?["statusRead"] is { } read) record["dates"]!["statusRead"] = read;   // RL.4
    }

    /// <summary>D617 shared, D623 (3): prod's record on the same tested branch: the uat record's facts, kind promotion, pointing
    /// to it, "same branch as tested".</summary>
    static JsonObject Promotion(string root, JsonObject tested, string testedPath, string to, string branch, string head)
    {
        var testedTarget = (string)tested["target"]!["ref"]!;
        var description = (string)tested["mr"]!["description"]!;
        var mrNumber = (int?)tested["mr"]!["number"];
        var same = $"Same branch as tested on `{testedTarget}`: `{branch}` at `{ReleaseBuild.Short(head)}`, the head its record tested " +
            $"(`{testedPath}`{(mrNumber is { } n ? $", MR !{n}" : "")}). The details below are the ones made against `{testedTarget}`";
        var record = tested.DeepClone().AsObject();
        record["kind"] = "promotion";
        record["target"] = new JsonObject { ["ref"] = to, ["commit"] = ReleaseGit.RunOrFail(root, "rev-parse", $"refs/remotes/origin/{to}").Trim() };
        record["source"] = new JsonObject { ["ref"] = branch, ["commit"] = head };
        record["mr"] = new JsonObject { ["number"] = null, ["url"] = null, ["title"] = $"Release {branch} into {to}", ["description"] = "" };
        record["dates"] = new JsonObject { ["built"] = (string?)tested["dates"]!["built"], ["mrOpened"] = null, ["merged"] = null };
        record["mergedBy"] = null;
        record["deploy"] = new JsonObject { ["result"] = "unknown", ["at"] = null, ["url"] = null };
        record["promotes"] = new JsonObject { ["branch"] = branch, ["record"] = testedPath, ["sameAsTested"] = true, ["differences"] = new JsonArray() };
        record.Remove("jira");
        // Bar 6: prod's own head (merge into prod, its deploy), then the tested check's details; one written before bar 6 has no
        // marker, so all of it below its title.
        var at = description.IndexOf(ReleaseRecord.BodyMarker, StringComparison.Ordinal);
        var firstBreak = description.IndexOf('\n');
        var rest = at >= 0 ? description[at..] : firstBreak >= 0 ? description[(firstBreak + 1)..].TrimStart('\n') : "";
        // The tested head's ⚠ line (its review made against an older target) stays: prod's MR is read from the same check.
        var stale = at < 0 ? null : description[..at].Split('\n').LastOrDefault(l => l.StartsWith("⚠ ", StringComparison.Ordinal));
        record["mr"]!["description"] = ReleaseRecord.Head(record, stale, same) + rest;
        return record;
    }

    static List<JsonNode> TargetOnly(string root, JsonObject state)
    {
        var plan = state["plan"] as JsonObject;
        var list = plan?["targetOnly"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        return [.. list.Select(c => (JsonNode)new JsonObject
        {
            ["commit"] = (string?)c["commit"], ["short"] = (string?)c["short"], ["subject"] = (string?)c["subject"], ["tickets"] = c["tickets"]?.DeepClone() ?? new JsonArray(),
        })];
    }

    static bool Untracked(string root, string path) => ReleaseGit.Run(root, ["ls-files", "--error-unmatch", "--", path]) is null;

    // ---- status ----

    public static JsonObject Status(StangentRepo repo, ICodeHost host, StatusOptions o, TimeProvider time, Action<TimeSpan>? sleep = null)
    {
        var root = repo.Root;
        var src = ReleaseRecords.Fetch(root, host);
        var all = ReleaseRecords.All(root, src.At);
        var chosen = all.Where(r => (int?)r.Record["mr"]?["number"] is not null)
            .Where(r => o.Branch is null ? !Final(r.Record) : (string?)r.Record["branch"]?["name"] == o.Branch).ToList();
        if (o.Branch is not null && chosen.Count == 0)
            throw new StangentException("not_found", $"No record of {o.Branch} with an MR on {(src.BranchHead is null ? src.DefaultBranch : ReleaseRecords.Branch)}.", ExitCodes.NotFound);
        var names = repo.Config.Release.DeployChecks;
        var current = chosen.Select(r => (r.Path, Before: CanonicalJson.Serialize(r.Record), Record: r.Record.DeepClone().AsObject())).ToList();

        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        void ReadAll()
        {
            // One release the host can't read (a 403 on its checks) is named; the others go on.
            foreach (var (path, _, record) in current)
            {
                try { Read(host, record, names); errors.Remove(path); }
                catch (StangentException e) { errors[path] = e.Message; }
            }
        }
        ReadAll();
        var reads = o.Wait > TimeSpan.Zero ? (int)Math.Ceiling(o.Wait / Poll) : 0;
        for (var i = 0; i < reads && current.Any(c => (string?)c.Record["deploy"]?["result"] == "running"); i++)
        {
            (sleep ?? Thread.Sleep)(Poll);
            ReadAll();
        }

        var files = new Dictionary<string, string?>(StringComparer.Ordinal);
        var releases = new JsonArray();
        var stamp = Stamp(time);
        var news = 0;
        foreach (var (path, before, record) in current)
        {
            var changed = CanonicalJson.Serialize(record) != before;
            // RL.4: every good read is kept and written, even when nothing else changed, so a reader can tell a record nobody
            // has read for days from one read an hour ago. A read the host refused keeps the last good one.
            var read = !errors.ContainsKey(path);
            if (read) record["dates"]!["statusRead"] = stamp;
            Check(record);
            if (changed) news++;
            if (changed || read) foreach (var (k, v) in ReleaseRecords.Files(path, record)) files[k] = v;
            releases.Add(new JsonObject
            {
                ["branch"] = (string?)record["branch"]!["name"], ["target"] = (string?)record["target"]!["ref"], ["record"] = path,
                ["mr"] = new JsonObject { ["number"] = (int?)record["mr"]!["number"], ["url"] = (string?)record["mr"]!["url"], ["state"] = (string?)record["mr"]!["state"] },
                ["mergedBy"] = (string?)record["mergedBy"], ["merged"] = (string?)record["dates"]!["merged"],
                ["deploy"] = record["deploy"]!.DeepClone(), ["changed"] = changed, ["error"] = errors.GetValueOrDefault(path),
                ["jira"] = (string?)record["deploy"]!["result"] == "passed" && record["jira"] is null
                    ? $"stangent release tickets --branch {record["branch"]!["name"]}{(Twins(all, record) ? $" --to {record["target"]!["ref"]}" : "")}" : null,
            });
        }
        JsonObject? published = null;
        // RL.4 (fresh check): read times alone go only onto a records MR already open. Opening one for them would never end:
        // merging it is a push to the default branch, which runs `release status --push` again, whose new read time would open
        // the next one (and a record whose deploy reads unknown is never final).
        if (o.Push && files.Count > 0)
            published = ReleaseRecords.Publish(root, host, src, files, $"Release records: {files.Count / 2} updated by release status", onlyOntoOpen: news == 0);

        var parts = releases.OfType<JsonObject>().Select(r =>
            $"{r["branch"]} → {r["target"]}: MR !{r["mr"]!["number"]} {r["mr"]!["state"]}" +
            ((string?)r["mergedBy"] is { } by ? $" (merged by {by})" : "") + $", deploy {r["deploy"]!["result"]}" +
            ((string?)r["jira"] is { } j ? $"; tell the ticket tracker with `{j}`" : "") + ((string?)r["error"] is { } e ? $"; ⚠ not read: {e}" : "")).ToList();
        var summary = releases.Count == 0 ? "No release waits for its merge or deploy." : string.Join("; ", parts) + ".";
        var timesOnly = files.Count / 2 - news;
        summary += !o.Push ? (news == 0 ? "" : $" {news} record(s) changed, not written (no --push).")
            : published is not null ? $" {files.Count / 2} record(s) updated on {ReleaseRecords.Branch} (MR !{published["number"]}){(timesOnly > 0 ? $", {timesOnly} with only the time they were read" : "")}."
            : files.Count == 0 ? "" : news > 0 ? $" {news} record(s) changed; {ReleaseRecords.Branch} already had them."
            : " Nothing new read: the read time alone isn't written while no records MR is open (one would open after every merge of it).";
        return new JsonObject { ["releases"] = releases, ["records"] = published, ["summary"] = summary };
    }

    /// <summary>A shared branch's uat and prod records both name it: then the target says which.</summary>
    static bool Twins(List<(string Path, JsonObject Record)> all, JsonObject record) =>
        all.Count(r => (string?)r.Record["branch"]?["name"] == (string?)record["branch"]!["name"]) > 1;

    /// <summary>Nothing left to read: closed unmerged, or merged with the deploy passed or failed.</summary>
    static bool Final(JsonObject r) => (string?)r["mr"]?["state"] == "closed"
        || ((string?)r["mr"]?["state"] == "merged" && (string?)r["deploy"]?["result"] is "passed" or "failed");

    /// <summary>D623: the MR read, then the checks on its merge commit; only reads, never retries or deploys.</summary>
    static void Read(ICodeHost host, JsonObject record, IReadOnlyList<string> names)
    {
        var mr = host.Read((int)record["mr"]!["number"]!);
        record["mr"]!["state"] = mr.State;
        record["mr"]!["url"] = mr.Url;
        if (mr.State != "merged") return;
        record["mergedBy"] = mr.MergedBy;
        record["dates"]!["merged"] = mr.MergedAt;
        record["mr"]!["mergeCommit"] = mr.MergeCommit;
        if (mr.MergeCommit is null) return;
        var checks = host.Checks(mr.MergeCommit, mr.Base, names);
        record["deploy"] = new JsonObject
        {
            ["result"] = checks.Result, ["at"] = checks.At, ["url"] = checks.Url,
            ["checks"] = new JsonArray([.. checks.Checks.Select(c => (JsonNode)new JsonObject { ["name"] = c.Name, ["result"] = c.Result, ["url"] = c.Url })]),
        };
    }

    internal static void Check(JsonObject record)
    {
        var errors = SchemaRegistry.Embedded.ValidateDeep(ReleaseRecord.Contract, record.ToJsonString());
        if (errors.Count > 0) throw new StangentException("invalid_record", $"The release record breaks {ReleaseRecord.Contract} (a Stangent bug).", ExitCodes.Failed, errors);
    }

    internal static string Stamp(TimeProvider time) => time.GetUtcNow().UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
