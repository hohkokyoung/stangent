using Stangent.Core.Evidence;

namespace Stangent.Core.State;

/// <summary>Who made a move. <c>code</c> and <c>person</c> may; an <c>agent</c> never decides state (D18, D60).</summary>
public sealed record StateActor(string Kind, string Name)
{
    public const string CodeKind = "code", PersonKind = "person", AgentKind = "agent";
    public static StateActor Code(string name) => new(CodeKind, name);
    public static StateActor Person(string name) => new(PersonKind, name);
    public static StateActor Agent(string name) => new(AgentKind, name);
}

/// <summary>One legal move and who may make it.</summary>
public sealed record StateRule(string From, string To, IReadOnlyList<string> Who);

/// <summary>
/// One lifecycle: its first states and its legal moves. <see cref="Field"/> is the JSON field that holds the state, when
/// the field holds the state's own name; <see cref="NullState"/> is the state a null or missing field means.
/// </summary>
public sealed record StateKind(string Name, string HistoryFile, IReadOnlyList<string> Initial, IReadOnlyList<StateRule> Moves,
    string? Field = null, string? NullState = null, IReadOnlyList<string>? ClearedOnNull = null)
{
    public IEnumerable<string> States => Initial.Concat(Moves.SelectMany(m => new[] { m.From, m.To })).Distinct();
}

/// <summary>
/// The tables (D114). Only real lifecycles are here: a stored thing moving over time, with code or a person deciding.
/// What one command returned isn't (<c>docs/foundation.md</c>). No table lets an agent move anything.
/// </summary>
public static class StateKinds
{
    public const string TraceDecision = "trace-decision", FindingSeverity = "finding-severity",
        Proof = "proof", ProofConfirmation = "proof-confirmation", DraftPosted = "draft-posted",
        PageRun = "page-run", PageCorrection = "page-correction", TicketStep = "ticket-step",
        FsdSectionMatch = "fsd-section-match", FindingReview = "finding-review", FsdReviewRun = "fsd-review-run", FsdWriteRun = "fsd-write-run", FsdViewRun = "fsd-view-run", FsdSentenceRun = "fsd-sentence-run", GroupsRun = "groups-run", TestsWordsRun = "tests-words-run", TestsReadRun = "tests-read-run", TestsFillRun = "tests-fill-run", SkillLearnRun = "skill-learn-run", SkillReviewRun = "skill-review-run", PrExplainRun = "pr-explain-run", PrReadRun = "pr-read-run", PrProveRun = "pr-prove-run",
        FixRun = "fix-run", ReleaseBuild = "release-build", AcceptanceTests = "acceptance-tests", FindingStanding = "finding-standing", FindingSecurity = "finding-security";

    // Committed state gets committed history; run state in .stangent/ gets history beside it, ignored the same way.
    const string TraceHistory = "specs/trace-history.jsonl",
        TicketHistory = ".stangent/tickets/state-history.jsonl", FsdHistory = "specs/fsd/history.jsonl";

    static readonly string[] Code = [StateActor.CodeKind], Person = [StateActor.PersonKind];
    static StateRule By(string[] who, string from, string to) => new(from, to, who);
    static StateRule[] Each(string[] who, string from, params string[] to) => [.. to.Select(t => By(who, from, t))];

    static readonly string[] Decisions = ["agree", "code-wrong", "fsd-wrong", "page-wrong", "defer", "accepted", "not-a-difference"];
    public static readonly string[] Verdicts = ["stands", "refuted", "page-gap", "unreachable", "cant-tell"];
    static readonly string[] Outcomes = ["reproduced", "not-reproduced", "not-reproduced-flaky", "not-provable", "failed"];

    public static readonly IReadOnlyList<StateKind> All =
    [
        // D58: a person decides and can change their mind. Code only ever drops a decision back. A person removing one
        // by hand in a PR is seen when the merge is attributed.
        new(TraceDecision, TraceHistory, ["undecided"],
        [
            .. Decisions.Select(d => By(Person, "undecided", d)),
            .. Decisions.SelectMany(from => Decisions.Where(to => to != from).Select(to => By(Person, from, to))),
            .. Decisions.Select(d => new StateRule(d, "undecided", [StateActor.CodeKind, StateActor.PersonKind])),
        ], Field: "decision", NullState: "undecided", ClearedOnNull: ["decided_by", "decided_on"]),

        // D118: code starts a finding ungraded and a person grades it, and can change their mind. An agent never does, and code can't judge the effect on users.
        new(FindingSeverity, TraceHistory, [Severity.Ungraded],
            [.. Severity.All.SelectMany(from => Severity.All.Where(to => to != from).Select(to => By(Person, from, to)))], Field: "severity"),

        // D119 (fix round): a quote proves the text exists, not that it supports the verdict, so a person confirms a refuted or unreachable one, or sends it back to the BA.
        // Code sends one back when a person's decision on it drops, and lets go of a review when the verdict it was about moves. An agent never does.
        new(FindingReview, TraceHistory, ["waiting"],
        [
            .. Each(Person, "waiting", "confirmed"), By(Person, "sent-back", "confirmed"),
            new StateRule("waiting", "sent-back", [StateActor.CodeKind, StateActor.PersonKind]), new StateRule("confirmed", "sent-back", [StateActor.CodeKind, StateActor.PersonKind]),
            .. Each(Code, "confirmed", "waiting"), By(Code, "sent-back", "waiting"),
        ], Field: "review", NullState: "waiting", ClearedOnNull: ["review_note", "review_hash"]),

        // D122: what happened to a decided finding, beside the decision and its drop-back (D58, D118), which are unchanged. Code marks it `recheck` when the decision dropped because
        // what it rested on changed, and `gone` when a new build no longer finds it. A person deciding again clears `recheck`. A finding that comes back is `recheck`, never decided again by itself.
        new(FindingStanding, TraceHistory, ["current"],
        [
            .. Each(Code, "current", "recheck", "gone"), By(Code, "recheck", "gone"), By(Code, "gone", "recheck"),
            new StateRule("recheck", "current", [StateActor.CodeKind, StateActor.PersonKind]),
        ], Field: "standing", NullState: "current", ClearedOnNull: ["standing_note", "standing_hash"]),

        // D141, D148: an agent says a finding touches security, and only code writes the flag, once its citation passes. Only a person answers it. Code lets go of an answer when
        // what it was given on changes, which reopens the flag. Nothing moves a flag back to `unflagged`, so it can't close by itself. An agent never moves it.
        new(FindingSecurity, TraceHistory, ["unflagged"],
        [
            By(Code, "unflagged", "unanswered"),
            .. Each(Person, "unanswered", "confirmed", "not-security"), By(Person, "confirmed", "not-security"), By(Person, "not-security", "confirmed"),
            .. Each(Code, "confirmed", "unanswered"), By(Code, "not-security", "unanswered"),
        ], Field: "security_state", NullState: "unflagged"),

        // The latest attempt's outcome: any attempt can follow any other, so the table holds the values and who moves them.
        new(Proof, TicketHistory, Outcomes,
            [.. Outcomes.SelectMany(from => Outcomes.Where(to => to != from).Select(to => By(Code, from, to)))], Field: "outcome"),

        // D96: only a developer makes a reproduced failure a bug. A new attempt clears it. Confirming again names a new person.
        new(ProofConfirmation, TicketHistory, ["unconfirmed"],
        [
            By(Person, "unconfirmed", "confirmed"), By(Person, "confirmed", "confirmed"), By(Code, "confirmed", "unconfirmed"),
        ], NullState: "unconfirmed"),

        // D74: posted under a person's own login. --again posts twice. Making the draft again starts it over.
        new(DraftPosted, TicketHistory, ["unposted"],
        [
            By(Person, "unposted", "posted"), By(Person, "posted", "posted"), By(Code, "posted", "unposted"),
        ], NullState: "unposted"),

        // T.1: a person proposes a page correction, a person approves or refuses it, and an approved one can be withdrawn. Never code, never an agent.
        new(PageCorrection, ".stangent/spec/state-history.jsonl", ["proposed"],
            [.. Each(Person, "proposed", "approved", "rejected"), By(Person, "approved", "withdrawn")], Field: "state"),

        // The AI steps' runs (D60). `prepare` starts a new run from nothing, so a restart is a first state, not a move.
        new(PageRun, ".stangent/spec/state-history.jsonl", ["write"],
        [
            .. Each(Code, "write", "verify", "done", "failed"), .. Each(Code, "verify", "fix", "done", "failed"), .. Each(Code, "fix", "done", "failed"),
        ], Field: "stage"),

        // D341: one review run, from its prepare; one retry at most; a failed run is prepared again from nothing.
        new(FsdReviewRun, ".stangent/fsd/state-history.jsonl", ["prepared"],
            [.. Each(Code, "prepared", "retry", "checked", "failed"), .. Each(Code, "retry", "checked", "failed")], Field: "stage"),

        // Phase fs layer 4 (D387): one `fsd write` AI run for a document's code-right rulings; one retry at most for the drafts
        // that failed; a new `fsd write` prepares it again from nothing.
        new(FsdWriteRun, ".stangent/fsd/state-history.jsonl", ["prepared"],
            [.. Each(Code, "prepared", "retry", "checked", "failed"), .. Each(Code, "retry", "checked", "failed")], Field: "stage"),

        // D416: one `fsd view` AI run wording a document's linked flows for the PM's view; one retry at most; a new `fsd view`
        // prepares it again from nothing.
        new(FsdViewRun, ".stangent/fsd/state-history.jsonl", ["prepared"],
            [.. Each(Code, "prepared", "retry", "checked", "failed"), .. Each(Code, "retry", "checked", "failed")], Field: "stage"),

        // D802: one FSD sentence checked alone; one retry at most; a new `fsd sentence` prepares it again from nothing.
        new(FsdSentenceRun, ".stangent/fsd/state-history.jsonl", ["prepared"],
            [.. Each(Code, "prepared", "retry", "checked", "failed"), .. Each(Code, "retry", "checked", "failed")], Field: "stage"),

        // D761: one `groups decide` AI run placing the behaviours code couldn't; one retry at most; a new `groups decide` prepares it again.
        new(GroupsRun, ".stangent/groups/state-history.jsonl", ["prepared"],
            [.. Each(Code, "prepared", "retry", "checked", "failed"), .. Each(Code, "retry", "checked", "failed")], Field: "stage"),

        // D508: one `tests words` AI run wording behaviours and proposing edge cases for the PM's test pages; one retry at most; a
        // new `tests words` prepares it again from nothing.
        new(TestsWordsRun, ".stangent/tests/state-history.jsonl", ["prepared"],
            [.. Each(Code, "prepared", "retry", "checked", "failed"), .. Each(Code, "retry", "checked", "failed")], Field: "stage"),

        // D523 (3): one area of a `tests read` AI run (one call per area) reading whether tests check the paths code can't
        // switch off; one retry per area at most; a new `tests read` prepares it again from nothing.
        new(TestsReadRun, ".stangent/tests/read-history.jsonl", ["prepared"],
            [.. Each(Code, "prepared", "retry", "checked", "failed"), .. Each(Code, "retry", "checked", "failed")], Field: "stage"),

        // D525: one area of a `tests fill` AI run (one call per area) writing gap tests on the area's branch; one retry per area at
        // most; `failed` when the area has no test project to write in; a new `tests fill --replace` prepares it again.
        new(TestsFillRun, ".stangent/tests-fill/history.jsonl", ["prepared"],
            [.. Each(Code, "prepared", "retry", "checked", "failed"), .. Each(Code, "retry", "checked", "failed")], Field: "stage"),

        // D439: one `skills learn` AI run writing skills learned from the code; one retry at most; a new `skills learn` prepares
        // it again from nothing.
        new(SkillLearnRun, ".stangent/skills/state-history.jsonl", ["prepared"],
            [.. Each(Code, "prepared", "retry", "checked", "failed"), .. Each(Code, "retry", "checked", "failed")], Field: "stage"),
        // D442, D443: one `skills review` AI run checking a change against the repo's rule files; one retry at most; a new
        // `skills review` prepares it again from nothing.
        new(SkillReviewRun, ".stangent/skills/review-history.jsonl", ["prepared"],
            [.. Each(Code, "prepared", "retry", "checked", "failed"), .. Each(Code, "retry", "checked", "failed")], Field: "stage"),
        // D561: one part of a PR's change explained by AI (`pr review --max-cost`); one retry at most; a new change prepares
        // it again from nothing.
        new(PrExplainRun, ".stangent/pr/explain-history.jsonl", ["prepared"],
            [.. Each(Code, "prepared", "retry", "checked", "failed"), .. Each(Code, "retry", "checked", "failed")], Field: "stage"),
        // D574: the blind second reader's risks on one part of a PR's change, and the "prove it" check on one part's disputed
        // risks; one retry each at most; a new change (or new disputed risks) prepares them again from nothing.
        new(PrReadRun, ".stangent/pr/read-history.jsonl", ["prepared"],
            [.. Each(Code, "prepared", "retry", "checked", "failed"), .. Each(Code, "retry", "checked", "failed")], Field: "stage"),
        new(PrProveRun, ".stangent/pr/prove-history.jsonl", ["prepared"],
            [.. Each(Code, "prepared", "retry", "checked", "failed"), .. Each(Code, "retry", "checked", "failed")], Field: "stage"),

        // D343, D350: one ticket's fix loop. Code ends it; `fix start --replace` (a person's command) starts it again from any end.
        // D426: the test writer's tests pass code's checks (written); only a developer approves them, which freezes them.
        // Written again (a new hint) takes the approval away. D453: a ticket too thin to test leaves the writer's questions
        // instead (no tests); the developer's answers, as a hint, write the tests (or more questions).
        new(AcceptanceTests, TicketHistory, ["written", "questions"],
            [By(Person, "written", "approved"), By(Code, "approved", "written"), By(Code, "written", "written"),
             By(Code, "written", "questions"), By(Code, "approved", "questions"), By(Code, "questions", "written"), By(Code, "questions", "questions")], Field: "status"),

        new(FixRun, ".stangent/fix/state-history.jsonl", ["in-progress", "no-failing-test"],
        [
            .. Each(Code, "in-progress", "fixed", "gave-up", "test-disputed", "cap-hit", "check-failed"),
            .. new[] { "fixed", "gave-up", "test-disputed", "cap-hit", "check-failed", "no-failing-test" }.Select(end => By(Code, end, "in-progress")),
            By(Code, "in-progress", "no-failing-test"), By(Code, "in-progress", "in-progress"),
        ]),

        // Phase 7b layer 2 (D633): a release branch being built. It stops on a conflict until a person chooses (D614), and a
        // built one is built again when a ticket is dropped from it.
        new(ReleaseBuild, ".stangent/releases/state-history.jsonl", ["building"],
        [
            By(Code, "building", "stopped"), By(Code, "stopped", "building"), By(Code, "building", "built"), By(Code, "built", "building"),
        ], Field: "state"),

        // Points, prove and drafts: a run with no stage yet is running. `check` has no guard on these, so a second check
        // can move a finished run either way (listed as questionable in phases/0-foundation.md).
        new(TicketStep, TicketHistory, ["running"],
        [
            .. Each(Code, "running", "done", "failed"), By(Code, "failed", "done"), By(Code, "done", "failed"),
        ], Field: "stage", NullState: "running"),

        // D117, D385: a section of a new file code won't match on its own, in its comparison. A person settles it and can change
        // their mind. (Phase fs layer 5 removed fsd-candidate and fsd-section-answer with promote and section approval; their old
        // lines in specs/fsd/history.jsonl stay, and nothing reads them.)
        new(FsdSectionMatch, FsdHistory, ["doubtful"],
        [
            .. Each(Person, "doubtful", "same", "new", "removed"), By(Person, "same", "same"), By(Person, "same", "new"), By(Person, "new", "same"),
            By(Person, "removed", "same"), By(Code, "same", "doubtful"),
        ], Field: "state"),
    ];

    public static StateKind Get(string name) => All.FirstOrDefault(k => k.Name == name)
        ?? throw new StangentException("unknown_state_kind", $"No lifecycle named '{name}'. There are: {string.Join(", ", All.Select(k => k.Name))}.", ExitCodes.Usage);
}
