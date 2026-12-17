using Stangent.Core;
using System.Text.Json.Nodes;
using Stangent.Spec.Fsd;
using Stangent.Tickets;

namespace Stangent.Core.Tests;

/// <summary>Truth map layer 5 (D364, D374): <c>ticket pull</c> reads a <c>Ruling:</c> reply to the PM's posted question and
/// drafts it into <c>rulings.yaml</c> uncommitted; <c>rulings-check</c> shows the Jira author beside the git committer; a
/// drafted ruling backs no ticket until committed. On the shop FSD of <see cref="RulingsTests"/>, with the proof, the posted
/// draft and the pulled comments written by hand. No AI, no Jira.</summary>
public sealed class RulingRepliesTests : IDisposable
{
    const string Key = "SHOP-1";
    const string Outline = """
        % Shop
        # 1 Orders
        Orders ship within two days of payment.
        A refund sends the customer an email.
        """;

    readonly TempRepo archive = new();
    readonly TempRepo repo;

    public RulingRepliesTests()
    {
        repo = new TempRepo($"version: 1\nfsd: {{ archive: {{ name: a, path: '{archive.Root}', git: false }} }}\ncomponents:\n  truth-verdict: true\n");
        Git("init", "-q");
        Write("src/orders.ts", string.Join("\n", Enumerable.Range(1, 30).Select(i => $"// order line {i}")) + "\n");
        Write("src/config.ts", "// a\n// b\n// c\n");
        var file = Path.Combine(Root, "shop.docx");
        File.WriteAllBytes(file, DocxWriter.Write(Outline));
        FsdImport.Import(Repo, file);
        Committed.All(Repo);
        var document = FsdOutline.Load(Root, "shop");
        Write("specs/fsd/shop/review.json", new JsonObject
        {
            ["contract"] = "fsd-review", ["version"] = 2, ["doc"] = "shop", ["commit"] = "c0ffee", ["fsdVersion"] = (string)document["original"]!["hash"]!,
            ["runs"] = new JsonArray(new JsonObject { ["run"] = 1 }),
            ["findings"] = new JsonArray(
                Finding("F-001", "conflict", "A refund sends the customer an email.", "src/orders.ts:5"),
                Finding("F-002", "gap", "Orders ship within two days of payment.", "src/orders.ts:9")),
        }.ToJsonString());
        Rulings.Refresh(Repo, "shop");
        TruthMap.Check(Repo, "shop", out _);
        Commit("setup");
    }

    public void Dispose()
    {
        repo.Dispose();
        archive.Dispose();
    }

    string Root => repo.Root;
    StangentRepo Repo => StangentRepo.Discover(Root);
    string RulingsPath => Rulings.PathFor(Root, "shop");
    string TicketDir => Path.Combine(Root, ".stangent", "tickets", Key);

    static JsonObject Finding(string id, string state, string quote, string evidence) => new()
    {
        ["id"] = id, ["state"] = state, ["section"] = "1", ["sectionId"] = "S-0001", ["fsdQuote"] = quote, ["note"] = "The review's note.",
        ["evidence"] = new JsonArray(evidence), ["runs"] = new JsonArray(1),
    };

    void Write(string rel, string text)
    {
        var path = Path.Combine(Root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    void Git(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }

    void Commit(string message, string who = "Dev")
    {
        Git("add", "-A");
        Git("-c", $"user.name={who}", "-c", "user.email=x@x", "commit", "-q", "--allow-empty", "-m", message);
    }

    /// <summary>The truth map's entry for the quote, as the bundle lists it (with its doc, section and title).</summary>
    JsonObject BundleEntry(string quoteStart)
    {
        var map = JsonNode.Parse(File.ReadAllText(TruthMap.JsonPath(Root, "shop")))!.AsObject();
        var s = map["sections"]!.AsArray().OfType<JsonObject>().Single(x => (string)x["sectionId"]! == "S-0001");
        var e = (JsonObject)s["entries"]!.AsArray().OfType<JsonObject>().Single(x => ((string?)x["key"]!["quote"])?.StartsWith(quoteStart, StringComparison.Ordinal) == true).DeepClone();
        e["id"] = "T1"; e["doc"] = "shop"; e["section"] = "1"; e["sectionId"] = "S-0001"; e["title"] = "Orders";
        return e;
    }

    /// <summary>The proof stopped as unclear on <paramref name="entry"/>, and the questions draft asking the PM was posted as comment 100.</summary>
    JsonObject Asked(JsonObject? entry, string kind = "unclear")
    {
        var verdict = new JsonObject { ["verdict"] = kind, ["forced"] = kind == "unclear", ["entry"] = entry, ["quote"] = null, ["why"] = "nobody has ruled on it" };
        Write($".stangent/tickets/{Key}/bug-proof.json", new JsonObject
        {
            ["schemaVersion"] = 2, ["key"] = Key, ["outcome"] = "not-provable",
            ["attempts"] = new JsonArray(new JsonObject { ["outcome"] = "not-provable", ["noProof"] = kind, ["verdict"] = verdict }),
        }.ToJsonString());
        Write($".stangent/tickets/{Key}/drafts/questions-internal.json", new JsonObject
        {
            ["schemaVersion"] = 1, ["key"] = Key, ["kind"] = "questions", ["tone"] = "internal",
            ["text"] = "Which browser was it?\n\n" + TicketDrafts.TruthQuestion(verdict, "internal"),
            ["posted"] = new JsonObject { ["by"] = "Sam Dev", ["at"] = "2026-11-17T09:00:00Z", ["commentId"] = "100" },
        }.ToJsonString());
        return verdict;
    }

    static JsonObject Comment(string id, string author, string text) => new() { ["id"] = id, ["author"] = author, ["created"] = $"2026-11-17T1{id[^1]}:00:00Z", ["text"] = text };

    static JsonObject Pulled(params JsonObject[] after) => new()
    {
        ["key"] = Key,
        ["comments"] = new JsonArray([Comment("99", "Pat PM", "Ruling: an old line before the question"), Comment("100", "Sam Dev", "the question"), .. after]),
    };

    JsonObject Pull(params JsonObject[] after) => RulingReplies.Read(Repo, Key, Pulled(after));

    [Fact]
    public void A_reply_line_reads_as_a_fixed_word_or_the_pms_own_words()
    {
        Assert.Equal("the FSD is right", JiraRulings.RulingLine("**Ruling:** the FSD is right"));
        Assert.Equal("keep", JiraRulings.RulingLine("  ruling: keep"));
        Assert.Null(JiraRulings.RulingLine("Reply with a line starting `Ruling:`, for example `Ruling: the FSD is right`"));
        Assert.Null(JiraRulings.RulingLine("> Ruling: quoted from someone else"));
        Assert.Equal(new JiraRulings.Said("fsd-right", null), JiraRulings.Read("The FSD is right."));
        Assert.Equal(new JiraRulings.Said("code-right", null), JiraRulings.Read("code right"));
        Assert.Equal(new JiraRulings.Said("remove", null), JiraRulings.Read("Remove it!"));
        Assert.Equal(new JiraRulings.Said(null, "Refunds email the customer within an hour."), JiraRulings.Read("Refunds email the customer within an hour."));
        Assert.Null(JiraRulings.Read("  "));
        // A fixed word with more after it is asked back, not turned into a rule; marks and list bullets are allowed.
        Assert.NotNull(JiraRulings.Read("yes, it does that")!.Unclear);
        Assert.NotNull(JiraRulings.Read("Keep it - thanks")!.Unclear);
        Assert.Equal(new JiraRulings.Said("keep", null), JiraRulings.Read(JiraRulings.RulingLine("- Ruling: `keep`")!));
        Assert.Equal("fsd right", JiraRulings.RulingLine("1. **Ruling**: fsd right"));
    }

    [Fact]
    public void A_ruling_reply_is_drafted_into_its_entry_uncommitted_and_backs_no_ticket_until_committed()
    {
        Asked(BundleEntry("A refund sends"));
        var before = File.ReadAllLines(RulingsPath);
        var result = Pull(Comment("101", "Pat PM", "Thanks for asking.\n**Ruling:** the FSD is right"));
        Assert.Equal("drafted", (string)result["state"]!);
        Assert.Contains("not committed", (string)result["summary"]!);
        Assert.Contains("confirms it by committing", (string)result["summary"]!);
        var entry = Rulings.Load(Root, "shop").File!.All.Single(e => e.State == "conflict");
        Assert.Equal("fsd-right", entry.Ruling);
        Assert.Equal(("SHOP-1", "101", "Pat PM"), ((string)entry.Jira!["key"]!, (string)entry.Jira["comment"]!, (string)entry.Jira["author"]!));
        // Only the entry's ruling line changed and its jira line was added (D371's "only those lines change").
        var after = File.ReadAllLines(RulingsPath);
        Assert.Equal(before.Length + 1, after.Length);
        Assert.Equal(2, after.Except(before).Count());
        // Read again: already there, nothing written.
        Assert.Equal("already", (string)Pull(Comment("101", "Pat PM", "**Ruling:** the FSD is right"))["state"]!);

        var check = TruthMap.Check(Repo, "shop", out var ok);
        Assert.True(ok);
        var jira = Assert.Single(check["fromJira"]!.AsArray())!;
        Assert.Equal((false, "Pat PM"), ((bool)jira["committed"]!, (string)jira["jiraAuthor"]!));
        var drafted = TruthList.Build(Repo, ["src/orders.ts"])["entries"]!.AsArray().OfType<JsonObject>().Single(e => (string)e["state"]! == "conflict");
        Assert.False((bool)drafted["usable"]!);
        Assert.Contains("isn't committed yet", (string)drafted["why"]!);

        Commit("Rule SHOP-1", "Dana Lead");
        check = TruthMap.Check(Repo, "shop", out _);
        jira = check["fromJira"]![0]!;
        Assert.Equal((true, "Dana Lead", true), ((bool)jira["committed"]!, (string)jira["committer"]!, (bool)jira["differ"]!));
        Assert.Contains("on SHOP-1 by Pat PM (comment 101), confirmed by Dana Lead", TruthView.ReadAll(Root, "shop"));
        Assert.True((bool)TruthList.Build(Repo, ["src/orders.ts"])["entries"]!.AsArray().OfType<JsonObject>().Single(e => (string)e["state"]! == "conflict")["usable"]!);

        // The PM answers it again through Claude: the answer is theirs now, so its jira line goes.
        var map = JsonNode.Parse(File.ReadAllText(TruthMap.JsonPath(Root, "shop")))!.AsObject();
        var n = (int)map["sections"]!.AsArray().OfType<JsonObject>().SelectMany(x => x["entries"]!.AsArray().OfType<JsonObject>()).Single(e => (string)e["state"]! == "conflict")["n"]!;
        PmAnswers.Apply(Repo, "shop", n, "code", null, null);
        var answered = Rulings.Load(Root, "shop").File!.All.Single(e => e.State == "conflict");
        Assert.Equal(("code-right", null), (answered.Ruling, answered.Jira));
    }

    [Fact]
    public void Replies_that_dont_fit_or_disagree_are_listed_and_nothing_is_guessed()
    {
        Asked(BundleEntry("A refund sends"));
        var before = File.ReadAllText(RulingsPath);
        // `keep` doesn't answer "which is right?" about a conflict.
        var misfit = Pull(Comment("101", "Pat PM", "Ruling: keep"));
        Assert.Equal("listed", (string)misfit["state"]!);
        Assert.Contains("doesn't fit", (string)misfit["summary"]!);
        // Two people saying different things: for a person to settle.
        var split = Pull(Comment("101", "Pat PM", "Ruling: the FSD is right"), Comment("102", "Sam Dev", "Ruling: the code is right"));
        Assert.Equal("listed", (string)split["state"]!);
        Assert.Contains("different people", (string)split["summary"]!);
        // One person changing their mind settles it: each person's latest reply counts.
        var settled = Pull(Comment("101", "Pat PM", "Ruling: the FSD is right"), Comment("102", "Sam Dev", "Ruling: the code is right"), Comment("103", "Sam Dev", "Ruling: fsd right"));
        Assert.Equal("drafted", (string)settled["state"]!);
        Git("checkout", "--", "specs/fsd/shop/rulings.yaml");
        // Taken out of rulings.yaml by a person: not drafted again.
        Assert.Contains("taken out of rulings.yaml", (string)Pull(Comment("103", "Sam Dev", "Ruling: fsd right"))["summary"]!);
        // "Should the rule change?" isn't answered by yes or no.
        Asked(BundleEntry("A refund sends"), "contradicted");
        Assert.Contains("doesn't say what the rule is", (string)Pull(Comment("104", "Pat PM", "Ruling: no"))["summary"]!);
        Asked(BundleEntry("A refund sends"));
        // A comment with nothing after Ruling: is listed with why.
        var empty = Pull(Comment("101", "Pat PM", "Ruling:"));
        Assert.Equal("nothing follows `Ruling:`", (string)empty["replies"]![0]!["notRead"]!);
        // The proof moved on to another entry since the question was posted.
        var verdict = Asked(BundleEntry("A refund sends"));
        var proof = JsonNode.Parse(File.ReadAllText(Path.Combine(TicketDir, "bug-proof.json")))!.AsObject();
        proof["attempts"]![0]!["verdict"]!["entry"] = BundleEntry("Orders ship");
        File.WriteAllText(Path.Combine(TicketDir, "bug-proof.json"), proof.ToJsonString());
        Assert.Contains("has changed since the question was posted", (string)Pull(Comment("101", "Pat PM", "Ruling: fsd right"))["summary"]!);
        Assert.Equal(before, File.ReadAllText(RulingsPath));
        Assert.NotNull(verdict);
        Assert.Contains("starts with `yes` but says more", (string)Pull(Comment("101", "Pat PM", "Ruling: yes, it does that"))["replies"]![0]!["notRead"]!);
    }

    [Fact]
    public void A_bare_keep_from_jira_is_asked_back_and_the_sentence_alone_is_the_answer()
    {
        // D417: keeping code the FSD doesn't mention needs the PM's sentence; a bare keep (or "the code is right") is asked back.
        Asked(null);
        Write($".stangent/tickets/{Key}/bundle.json", """{ "points": [ { "kind": "file", "id": "src/config.ts" } ] }""");
        var before = File.ReadAllText(RulingsPath);
        foreach (var bare in new[] { "Ruling: keep", "Ruling: the code is right" })
        {
            var asked = Pull(Comment("101", "Pat PM", bare));
            Assert.Equal("listed", (string)asked["state"]!);
            Assert.Contains("say in one sentence what it should do", asked.ToJsonString());
            Assert.Equal(before, File.ReadAllText(RulingsPath));
        }
        var answered = Pull(Comment("101", "Pat PM", "Ruling: The config screen sets the shop's defaults."));
        Assert.Equal("drafted", (string)answered["state"]!);
        var own = Assert.Single(Rulings.Load(Root, "shop").File!.Undocumented);
        Assert.Equal(("restated", "The config screen sets the shop's defaults."), (own.Ruling, own.Statement));
    }

    [Fact]
    public void A_ticket_nothing_covered_gets_an_entry_of_its_own_that_a_review_refresh_keeps()
    {
        Asked(null);
        Write($".stangent/tickets/{Key}/bundle.json", """{ "points": [ { "kind": "file", "id": "src/config.ts" } ] }""");
        // One person's later reply replaces their earlier one, here one that didn't fit.
        var result = Pull(Comment("101", "Pat PM", "Ruling: the FSD is right"), Comment("102", "Pat PM", "Ruling: A deleted order disappears from the order list."));
        Assert.Equal("drafted", (string)result["state"]!);
        Assert.Equal("102", (string)result["replies"]![0]!["replacedBy"]!);
        var own = Assert.Single(Rulings.Load(Root, "shop").File!.Undocumented);
        Assert.Equal(("ticket:SHOP-1", "undocumented", "restated"), (own.KeyLink, own.State, own.Ruling));
        Assert.Equal("A deleted order disappears from the order list.", own.Statement);
        Assert.Equal(["src/config.ts"], own.Evidence);
        Assert.True(TruthMap.Check(Repo, "shop", out _)["ok"]!.GetValue<bool>());
        // A review refresh keeps it as it is: it was never a review finding, so "not found again" doesn't apply.
        Rulings.Refresh(Repo, "shop");
        own = Assert.Single(Rulings.Load(Root, "shop").File!.Undocumented);
        Assert.Null(own.NotFound);
        Assert.Equal("restated", own.Ruling);
        TruthMap.Check(Repo, "shop", out _);
        Assert.Contains("added from ticket SHOP-1, not a review finding", TruthView.ReadAll(Root, "shop"));
        // Committed, then new words from Jira: only the statement line changes, and that alone keeps it uncommitted.
        Commit("Rule SHOP-1", "Dana Lead");
        Assert.Equal("drafted", (string)Pull(Comment("103", "Pat PM", "Ruling: A deleted order leaves the order list at once."))["state"]!);
        Assert.False((bool)TruthMap.Check(Repo, "shop", out _)["fromJira"]![0]!["committed"]!);
        Assert.False((bool)TruthList.Build(Repo, ["src/config.ts"])["entries"]![0]!["usable"]!);
    }

    // ---- the dashboard's tickets (D721, D722) ---------------------------------------------------------------------------

    /// <summary>The ticket as pulled on this machine: its summary, status, site and comments.</summary>
    void PulledHere(params JsonObject[] after) => Write($".stangent/tickets/{Key}/ticket.json", new JsonObject
    {
        ["schemaVersion"] = 1, ["key"] = Key, ["source"] = "jira", ["site"] = "acme.atlassian.net",
        ["ticket"] = new JsonObject { ["key"] = Key, ["summary"] = "Refund email never arrives", ["status"] = "To Do" },
        ["comments"] = Pulled(after)["comments"]!.DeepClone(),
    }.ToJsonString());

    sealed class RecordingTracker : IIssueTracker
    {
        public List<(string Key, string Text)> Posted { get; } = [];
        public List<NewTicket> Made { get; } = [];
        public Task<string> CreateAsync(NewTicket ticket, CancellationToken ct = default)
        {
            Made.Add(ticket);
            return Task.FromResult($"SHOP-{Made.Count + 70}");
        }
        public string Source => "jira";
        public bool Replaying => false;
        public Task<Ticket> GetAsync(string key, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<SavedFile> DownloadAsync(Ticket ticket, TicketAttachment attachment, string destination, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<PostedComment> PostCommentAsync(string key, string markdown, CancellationToken ct = default)
        {
            Posted.Add((key, markdown));
            return Task.FromResult(new PostedComment(key, "42"));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    static JsonObject Linked(string root) =>
        Stangent.Dashboard.TicketLinks.Build(root, "shop", JsonNode.Parse(File.ReadAllText(TruthMap.JsonPath(root, "shop")))!.AsObject())["tickets"]!.AsArray().OfType<JsonObject>().Single();

    [Fact]
    public void A_ticket_asking_an_open_ruling_shows_with_its_latest_comment_and_waits_on_the_pm()
    {
        Asked(BundleEntry("A refund sends"));
        PulledHere(Comment("101", "Pat Reporter", "We'd like the email within the hour."), Comment("102", "Sam Dev", "Noted."));
        var t = Linked(Root);
        Assert.Equal(("SHOP-1", "Refund email never arrives"), ((string)t["key"]!, (string)t["title"]!));
        Assert.False(t.ContainsKey("status"));   // D799: the tracker alone says how far a ticket is
        Assert.Equal("https://acme.atlassian.net/browse/SHOP-1", (string?)t["url"]);
        var link = Assert.Single(t["entries"]!.AsArray())!;
        Assert.Equal(("S-0001|A refund sends the customer an email.", "proof"), ((string)link["entry"]!, (string)link["how"]!));
        Assert.True((bool)t["waiting"]!);
        Assert.Equal("2026-11-17T09:00:00Z", (string?)t["question"]!["at"]);
        // The latest comment after the question, Stangent's own posts left out.
        Assert.Equal(("Sam Dev", "Noted."), ((string)t["comment"]!["author"]!, (string)t["comment"]!["text"]!));
        // A replay's made-up site gets no link to the original.
        Assert.Null(Stangent.Dashboard.TicketLinks.Url("jira", "kavita-replay.invalid", "KAVR-1"));
        Assert.Equal("https://acme.youtrack.cloud/issue/KAVR-1", Stangent.Dashboard.TicketLinks.Url("youtrack", "acme.youtrack.cloud", "KAVR-1"));
    }

    [Fact]
    public void A_saved_ruling_is_posted_to_the_ticket_that_asked_once_and_a_pull_reads_it_as_already()
    {
        Asked(BundleEntry("A refund sends"));
        PulledHere();
        Git("config", "user.name", "Pat PM");
        var tracker = new RecordingTracker();
        using var writes = new Stangent.Dashboard.DashboardWrites(Root, _ => tracker);
        const string entry = "S-0001|A refund sends the customer an email.";

        // Nothing to post while it waits, nor while the answer isn't saved.
        Assert.Equal("not_ruled", Assert.Throws<StangentException>(() => writes.PostRuling("shop", Key, entry)).Code);
        var map = JsonNode.Parse(File.ReadAllText(TruthMap.JsonPath(Root, "shop")))!.AsObject();
        var n = (int)map["sections"]!.AsArray().OfType<JsonObject>().SelectMany(x => x["entries"]!.AsArray().OfType<JsonObject>()).Single(e => (string)e["state"]! == "conflict")["n"]!;
        writes.Rule("shop", [n], "code", null, PmAnswers.MapId(map));
        Assert.Equal("not_saved", Assert.Throws<StangentException>(() => writes.PostRuling("shop", Key, entry)).Code);
        Assert.Equal("not_linked", Assert.Throws<StangentException>(() => writes.PostRuling("shop", Key, "S-0001|Orders ship within two days of payment.")).Code);
        Assert.Empty(tracker.Posted);

        Commit("Rule SHOP-1", "Pat PM");
        TruthMap.Check(Repo, "shop", out _);
        Assert.False((bool)Linked(Root)["waiting"]!);
        var posted = writes.PostRuling("shop", Key, entry);
        var (key, text) = Assert.Single(tracker.Posted);
        Assert.Equal("SHOP-1", key);
        Assert.StartsWith("Ruling: the app is right\n\nRuled by Pat PM on ", text);
        Assert.Contains("in the FSD's §1 Orders, on “A refund sends the customer an email.”", text);
        Assert.Equal(("42", "Pat PM"), ((string)posted["commentId"]!, (string)posted["by"]!));
        Assert.Equal(entry, (string?)Linked(Root)["posted"]![0]!["entry"]);
        // Once: a second click says who posted it and when, and posts nothing.
        var again = Assert.Throws<StangentException>(() => writes.PostRuling("shop", Key, entry));
        Assert.Equal("already_posted", again.Code);
        Assert.Contains("by Pat PM", again.Message);
        Assert.Single(tracker.Posted);

        // The next pull finds the posted comment after the question: it is the ruling already saved, never drafted again.
        var before = File.ReadAllText(RulingsPath);
        var read = Pull(Comment("42", "Pat PM", text));
        Assert.Equal("already", (string)read["state"]!);
        Assert.Contains("posted from the dashboard", (string)read["summary"]!);
        Assert.Equal(before, File.ReadAllText(RulingsPath));

        // Another machine has no record beside the ticket: the post is still known by its own words, never drafted.
        File.Delete(Path.Combine(TicketDir, RulingPosts.FileName));
        Assert.Equal("already", (string)Pull(Comment("42", "Pat PM", text))["state"]!);
        // And it isn't posted a second time from there once a pull brought the comment in.
        PulledHere(Comment("42", "Pat PM", text));
        Assert.Equal("already_posted", Assert.Throws<StangentException>(() => writes.PostRuling("shop", Key, entry)).Code);
        Assert.Single(tracker.Posted);
        // Nor is the post taken for the reporter's latest comment.
        Assert.Null(Linked(Root)["comment"]);
    }

    /// <summary>D760: Save puts the new sentence into the FSD, so the finding is keyed by it: the ticket that asked still finds it.</summary>
    [Fact]
    public void A_ruling_whose_sentence_was_written_in_the_same_save_is_still_posted_to_the_ticket_that_asked()
    {
        Asked(BundleEntry("A refund sends"));
        PulledHere();
        Git("config", "user.name", "Pat PM");
        Git("config", "user.email", "pat@example.com");
        var tracker = new RecordingTracker();
        using var writes = new Stangent.Dashboard.DashboardWrites(Root, _ => tracker);
        TruthMap.Check(Repo, "shop", out _);
        var map = JsonNode.Parse(File.ReadAllText(TruthMap.JsonPath(Root, "shop")))!.AsObject();
        var n = (int)map["sections"]!.AsArray().OfType<JsonObject>().SelectMany(x => x["entries"]!.AsArray().OfType<JsonObject>()).Single(e => (string)e["state"]! == "conflict")["n"]!;
        writes.Rule("shop", [n], "code", "A refund sends the customer a text.", PmAnswers.MapId(map));
        writes.Save("shop");
        const string entry = "S-0001|A refund sends the customer a text.";
        var t = Linked(Root);
        Assert.Equal((entry, false), ((string?)t["entries"]![0]!["entry"], (bool)t["waiting"]!));
        writes.PostRuling("shop", Key, entry);
        var text = Assert.Single(tracker.Posted).Item2;
        Assert.StartsWith("Ruling: the app is right; the FSD now says “A refund sends the customer a text.”", text);
        Assert.Contains("on “A refund sends the customer an email.”", text);
        Assert.Equal("already_posted", Assert.Throws<StangentException>(() => writes.PostRuling("shop", Key, entry)).Code);
    }

    [Fact]
    public void A_ruling_changed_since_it_was_saved_is_not_posted()
    {
        Asked(BundleEntry("A refund sends"));
        PulledHere();
        var tracker = new RecordingTracker();
        using var writes = new Stangent.Dashboard.DashboardWrites(Root, _ => tracker);
        var map = JsonNode.Parse(File.ReadAllText(TruthMap.JsonPath(Root, "shop")))!.AsObject();
        var n = (int)map["sections"]!.AsArray().OfType<JsonObject>().SelectMany(x => x["entries"]!.AsArray().OfType<JsonObject>()).Single(e => (string)e["state"]! == "conflict")["n"]!;
        writes.Rule("shop", [n], "code", null, PmAnswers.MapId(map));
        Commit("Rule SHOP-1", "Pat PM");
        TruthMap.Check(Repo, "shop", out _);
        // The PM changes the answer; the map still says the old one is committed until it is rebuilt.
        File.AppendAllText(RulingsPath, "\n");
        Assert.Equal("not_saved", Assert.Throws<StangentException>(() => writes.PostRuling("shop", Key, "S-0001|A refund sends the customer an email.")).Code);
        Assert.Empty(tracker.Posted);
    }

    /// <summary>D799: "the FSD is right" asks for a change to the app, so once saved it becomes a ticket, once; "the app is right" never does.</summary>
    [Fact]
    public void A_saved_ruling_that_the_app_must_change_becomes_one_ticket_and_commits_nothing_else()
    {
        Write("stangent.yaml", File.ReadAllText(Path.Combine(Root, "stangent.yaml")) + "tickets: { site: acme.atlassian.net, projects: [SHOP] }\n");
        Git("config", "user.name", "Pat PM");
        Git("config", "user.email", "pat@example.com");
        Commit("tracker");
        var tracker = new RecordingTracker();
        using var writes = new Stangent.Dashboard.DashboardWrites(Root, _ => tracker);
        const string email = "S-0001|A refund sends the customer an email.", ship = "S-0001|Orders ship within two days of payment.";
        JsonObject Map() => JsonNode.Parse(File.ReadAllText(TruthMap.JsonPath(Root, "shop")))!.AsObject();
        int N(string state) => (int)Map()["sections"]!.AsArray().OfType<JsonObject>().SelectMany(x => x["entries"]!.AsArray().OfType<JsonObject>()).Single(e => (string)e["state"]! == state)["n"]!;
        string Refused(string entry) => Assert.Throws<StangentException>(() => writes.CreateRulingTicket("shop", entry)).Code;

        Assert.Equal("no_change_asked", Refused(email));
        writes.Rule("shop", [N("conflict")], "fsd", null, PmAnswers.MapId(Map()));
        Assert.Equal("not_saved", Refused(email));
        Commit("Rule the email", "Pat PM");
        TruthMap.Check(Repo, "shop", out _);
        Commit("map");
        // Another answer, not saved: creating the ticket must not save it.
        writes.Rule("shop", [N("gap")], "code", null, PmAnswers.MapId(Map()));
        Assert.Equal("no_change_asked", Refused(ship));

        var made = writes.CreateRulingTicket("shop", email);
        Assert.Equal("SHOP-71", (string?)made["ticket"]);
        Assert.False(made.ContainsKey("notCommitted"));
        var ticket = Assert.Single(tracker.Made);
        Assert.Equal(("SHOP", "Bug", "The app differs from the FSD: A refund sends the customer an email"), (ticket.Project, ticket.Type, ticket.Summary));
        Assert.StartsWith("Pat PM ruled on ", ticket.Description);
        Assert.Contains("> A refund sends the customer an email.", ticket.Description);
        Assert.Contains("- `src/orders.ts:5`", ticket.Description);
        Assert.Contains("rulings.yaml", GitOut("status", "--porcelain"));
        Assert.Equal(RulingTickets.FileFor("shop"), GitOut("show", "--name-only", "--format=", "HEAD").Trim());

        var linked = Linked(Root);
        Assert.Equal(("SHOP-71", "https://acme.atlassian.net/browse/SHOP-71"), ((string)linked["key"]!, (string)linked["url"]!));
        Assert.Equal((email, "created"), ((string)linked["entries"]![0]!["entry"]!, (string)linked["entries"]![0]!["how"]!));
        Assert.Equal("already_created", Refused(email));
        Assert.Single(tracker.Made);
    }

    [Fact]
    public void A_ruling_ticket_for_a_client_says_nothing_about_the_code()
    {
        var e = JsonNode.Parse("""
            { "key": { "link": "feature:email" }, "state": "undocumented", "ruling": "remove", "by": "Pat PM", "on": "2026-12-14", "pmNote": "Ask Sam first.",
              "notes": ["The app has “Email” in Settings. The FSD says nothing about it.", "Calls `MailService.Send`."], "evidence": ["src/mail.ts:3"], "link": { "title": "Settings" } }
            """)!.AsObject();
        Assert.Equal("Take out of the app: Email", RulingTickets.Summary(e));
        var client = RulingTickets.Words(e, null, code: false);
        Assert.StartsWith("Pat PM ruled on 14 Dec 2026: take it out of the app.", client);
        Assert.Contains("The app no longer has this: Email. All of it goes", client);
        foreach (var kept in new[] { "MailService", "src/mail.ts", "Ask Sam" })
        {
            Assert.DoesNotContain(kept, client);
            Assert.Contains(kept, RulingTickets.Words(e, null, code: true));
        }
    }

    string GitOut(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = Root, RedirectStandardOutput = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        var text = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return text;
    }
}
