# The fix loop (Phase 4)

One fix agent per bug, inside a loop run by code (D343). The agent plans and edits; code runs every check; a failed
check gives one retry, then the ticket goes back to a person. Once the code checks pass, the change is checked against the
repo's own committed rules (the `standards` check, D442, D446). Every fix is on its own branch in its own git worktree,
and nothing is ever pushed (D347). Plan: `phases/4-agents.md`. Decisions: D343–D360.

```
plugin/scripts/fix-run.sh --max-cost 3 SONB-14
started   SONB-14  start
retry     SONB-14  check        ← a check failed; the fixer's one retry
review    SONB-14  check        ← every code check passed; the standards reviewer runs
fixed     SONB-14  standards
fixed     SONB-14  fix
```

`/stangent:fix <KEY>` runs the same script. The ticket needs a **reproduced bug proof** first (`ticket-run.sh --prove`,
`docs/tickets.md`): the loop is bugs only, and its first-step test is the proof's (D346, D350).

## The steps

| command | what it does | who |
|---|---|---|
| `stangent fix start <KEY> [--base REF] [--replace]` | worktree `.stangent/fix/<KEY>/worktree`, branch `stangent/fix-<KEY>` from HEAD (or `--base`); the proof's test copied from the checkout and committed first, `test: reproduce <KEY>` | code |
| `stangent fix prepare <KEY> --context ticket\|bundle` | the fixer's input (`work/input.md`) and its limits | code |
| fixer (`stangent-fixer`'s instructions; started without `--agent`, D354) | edits in the worktree, returns its plan (`fixer-output` v1) as structured output | AI, multi-turn |
| `stangent fix check <KEY> --usage <result>` | the checks in order (five, and the style check, D431); one retry with the failures; all passed: the second look is prepared (D461), then, when the repo has committed rule files, the standards reviewer | code |
| fixer, second look (D461) | one short call after green: its own diff and every value-path place its change didn't touch; answers each `fixed` or `not-same` (`second-look-output` v1) | AI, multi-turn |
| `stangent fix look <KEY> --usage <result>` | the answers checked by code (one retry); any new edits checked again by every code check, put back if one fails | code |
| reviewer (`stangent-skill-reviewer`, D443) | reads the change and the rule files, read-only in the worktree, returns each added line that breaks a rule (`skill-reviewer-output` v1) | AI, multi-turn |
| `stangent fix standards <KEY> --usage <result>` | the reviewer's findings checked by code (one retry for the reviewer); a kept finding fails the `standards` check, which goes back to the fixer like any other | code |
| `stangent fix report <KEY>` | `report.md` and `agent-run.json` (`agent-run` v1); the run's telemetry event | code |

`fix start` refuses a ticket with no reproduced proof (`no_failing_test`: recorded, so `fix report` says "no failing
test" and the ticket goes to the developer), a checkout whose tracked files changed beyond the proof's test and
stangent's own folder (`dirty_base`; untracked files never reach the worktree, so they're only named in a warning, D353), and a ticket that already has a fix run unless `--replace` (which removes that worktree and branch; the earlier run's report, state, checks and transcripts are moved under `.stangent/runs/fix/<KEY>/<id>/`, named in the result's `earlierRun` and in the run's state history, AU.2). Each fix commit carries the trailers `Stangent-Fix: <KEY>`, `Stangent-Run: <id>` (from a driver) and `Stangent-Ticket-Version: <version>` (AU.8).
It also copies into the worktree, git-ignored: `stangent.yaml` if the repo doesn't track it, the proof (with the
repo's path in its build arguments moved to the worktree, so `--verify` builds the worktree's code) and the graph (so
the rebuild in check 5 is incremental).

**`--context` (D345, D357).** `files`, the default: the ticket (summary, description, comments, the bug's fields), the
code (the worktree), the failing test with its failure, the file finder's starting files as a list, and **where the
ticket's value goes** (the bundle's `valuePath`, D458: the places the graph says the value may reach; a second change
often sits at one). `ticket`: the same without the files or the value path. `bundle`: the whole ticket bundle as `docs/tickets.md` describes it (starting points, pages,
FSD sections, impact, attachments). Only `bundle` allows an FSD reason. D345 measured `ticket` against `bundle`: both
fixed all 12 unit-test bugs, the bundle for 27% more tokens, so it failed its bar and `files` became the default.

**The project's own instructions (D430).** Every `--context` also gets the repo's committed standing files (`CLAUDE.md`,
`.claude/CLAUDE.md`, `AGENTS.md`, each whole up to 16,000 characters) and a list of its committed skills
(`.claude/skills/<folder>/SKILL.md`: folder, description, path) to read with Read before editing. Untracked or
malformed ones are left out. **Pinned packs go in too (D703, reversing D435)**, listed after the repo's own skills and
marked "(online pack)"; the input says the repo's own files win, then its own skills, then the packs. The fixer may not
edit any of them. The feature test writer gets the same. Not through Claude
Code's skill loader: that needs `--disable-slash-commands` dropped, which also hands the step Claude Code's own skills.

## A known edge case (D636, D794, D796)

An edge case the PM called critical or important becomes a ticket in the project's own tracker, by **Create ticket** on its row in the dashboard's Tests tab or
`stangent ticket create EDGECASE-48213077`, in the first project of `tickets.projects`, under that person's login, once only. Its words are the bug, the PM's note what should
happen, with the code lines it cites (left out with `tickets.tone: client`). `specs/tests/tickets.json` says which ticket each became; the page commits it, the command leaves that to you.

`fix-run.sh --max-cost 3 PROJ-12` then fixes it, as does its `EDGECASE-…` key: the methods holding its cited lines are the starting points, so no file finder is paid; its bug proof
runs first under the same cap; then the loop as for any bug, and with no failing test it stops there. Refused until the PM's answer is committed, and while the tracker has no ticket
for it. A project with no tracker (`tickets.site` empty) fixes it by its `EDGECASE-…` key, as a ticket on this machine only.

Once the fix is merged, the case leaves the list when its behaviour is worded again; until then it says its code changed.

## The plan (D344)

Each change names **where**, **why** and **reach**:

```json
{ "changes": [ { "file": "src/NzbDrone.Core/Tv/SeriesService.cs", "point": "SeriesService.UpdateSeries",
    "why": { "kind": "ticket", "quote": "monitoring resets after I edit the series" } } ] }
```

- `point`: a graph id, or a name declared in that file; code resolves it in the graph at the base commit. Left out
  only for a new file.
- `why`: exactly one of `ticket` (a quote), `fsd` (a bundle section id and a quote from it), `test` (a test's name).
- `reach`: never the agent's. Code fills it from the base graph, as `graph impact --file` walks it: every file of
  code (not tests) the change's file reaches. Stored in `.stangent/fix/<KEY>/task-plan.json` (`task-plan` v1).

A fixer that can't fix it here makes no edits and gives `gaveUp` with why: the report says so and the ticket goes back.

**A wrong test (D447 (c), D448).** A failing test means the code is wrong until the test is shown wrong against the
ticket or the FSD and a person confirms it; no agent changes a test to turn it green. The fixer's honest way out when
the test is wrong and the code right (the ticket says GST is 20%, the code computes 20%, the test expects 30%) is a
`testWrong` answer: an empty `changes`, no `gaveUp`, no edits left in the worktree, and the test's full name, the line
in its file that's wrong, why, and what's right quoted word for word from the ticket (`kind: "ticket"`) or, with
`--context bundle`, an FSD section (`kind: "fsd"`, `section`). Code checks its form as check 1 (`plan`): no edits, the
test one this round must turn green (the proof's, or one of the current slice's acceptance tests), the line in that
test's file and not blank, the quote word for word (`Quotes.InText`, as for a plan's reasons). It passes → the ticket
stops `test-disputed`, nothing kept, no build or test run; the report's "The test is disputed" section shows the claim
(the line as the file has it) for a person, who reads it against the quote and decides: the test wrong, they change it
(or prove the ticket again) and start again with `--replace`; the test right, the code is wrong and the ticket goes to
the developer. It fails → a failed `plan` check, sent back with the retry like any other (the retry may undo its edits
and claim again, or fix the code). Code never judges whether the test is wrong, only that the claim is checkable.
`agent-run.json`'s `testDisputed` holds the claim as code checked it.

## The checks, in order (D343, D346, D350)

The first that fails stops the round; its output goes back to the fixer for the one retry, with its edits still in the
worktree. Each check's full output is in `.stangent/fix/<KEY>/checks/round-<n>-<i>-<name>.txt`.

| # | check | passes when |
|---|---|---|
| 1 | plan | it matches `fixer-output` v1; every point is in the base graph in its file; every quote is word for word (`Quotes.InText`: whitespace collapsed, at least 4 words or a whole line); every test name is the proof's test or a test in the graph; no planned file holds existing tests (D352) |
| 2 | files | every file edited since the test's commit (the proof test, `.stangent/` and a copied `stangent.yaml` left out) is a planned file or in a planned file's reach (tests are never reach, D352); an edited proof test fails it |
| – | style (D431) | the repo's own linters, run by code on the edited files, report no problem the fix added: eslint, stylelint and prettier where the repo configures them (each file linted from the checkout, where the tools are installed, with the worktree's text on stdin), `dotnet format whitespace` for C# under an `.editorconfig` (on a scratch copy holding the file and the `.editorconfig` files above it). Each file is linted as the base had it and as the fix left it; only problems not there before fail (errors only: eslint and stylelint warnings don't count). Prettier inside eslint (`plugin:prettier`) is reported once, through eslint. A configured linter that isn't installed or crashes is listed and makes the check **not checked**; no config for the changed files skips it. Analyzers run in the build. Unnumbered so checks 3–5 keep the numbers the decisions use |
| 3 | build | the proof target's build command succeeds in the worktree (skipped for a target with none) |
| 4 | tests | the proof's `--verify` (D105) in the worktree gives `passed`: the test passes and a full run of its target shows no other test newly failing; other tests not checked (the full run timed out or gave none) fail it too (D352). `new-failures`, `same-failure`, `different-failure`, `not-compiled`, `not-run` and an edited test fail it. A Playwright proof's "other tests" are the browser specs near the change (D425, below) |
| 5 | test reach | the graph, rebuilt in the worktree, puts the proof's test among the tests reaching a planned point; for a Playwright proof, whose spec is linked to screens not points, it passes when the spec opens a screen a planned point reaches ("screen-level" in the summary, D428). A graph that can't be rebuilt (or a plan of only new files) is **not checked**, never passed |
| – | standards (D442, D446) | after every check above passed: no added line breaks the repo's committed rules, as the reviewer judges and code checks (below). Unnumbered, as the style check |

All pass → `fixed` (with "test reach not checked" or "standards not checked" when either couldn't tell). Round 2 fails →
`check-failed`. A standards failure takes the same one retry as any other check: when round 1 fails another check and
round 2 then breaks a rule, the ticket stops `check-failed` with the green code on the branch (D446).

## The second look (D461)

D460 found the value path (D458) held the bug's second place every time, and the fixer still stopped once its test
passed. So after every code check of a round passes, before the standards check, the fixer gets **one more short call of
its own** (15 turns, $0.50 at most, inside the ticket's cap): its change as a diff, and **every place on the bundle's value
path its change didn't touch** (touched means the diff overlaps the place's lines at the base, so a sibling method in the
same file is still asked). Knowing the flaw it just fixed, it answers each place: `fixed` (it changed that place now) or
`not-same` (why, and one line of that place's code, copied). Code checks: every place answered once; `fixed` only where
the place's lines now differ from the base; the `not-same` line equal word for word (spacing aside, at least 6
characters) to a whole line among that place's lines at the base, so the answer comes from reading the place. One retry
for the look, inside the same $0.50; a look that ends without checked answers has its edits put back.
Edits it made join the plan (`changes`) and **every code check runs again**; if one fails, the look gets its one retry
with that failure, its edits still in place (D463 (1): SONB-15's right second fix was lost to a citation error in its
plan); failing again, the look's edits are put back and the first fix stands (`second-look` not checked, `reverted`). A look that still answers badly is recorded as not
checked: it never turns a green fix red. Skipped with `--context ticket` (no value path), a bundle with no value path, a
change that touched every place, or nothing left of the cap; once per run, a feature's per slice. `agent-run` records
each look (`looks`) and its calls (steps named `look`). Example, SONB-15: the fix loosens `ResolutionSpecification`'s
validator; the look asks about `SourceSpecification`, which has the same `NotEmpty` rule.

## The standards check (D442, D446)

The code anyone writes here should follow the team's committed rules: the standing files (`CLAUDE.md`,
`.claude/CLAUDE.md`, `AGENTS.md`), every skill's `SKILL.md` (pinned packs included: a reviewer writes no code, D438) and
`DESIGN.md`, tracked only, as the worktree has them. Code can't read a rule written in words, so **whether a line breaks a
rule is the reviewer agent's judgment**; **code checks the claim and enforces the consequence** (D442 (2)), the same check
`stangent skills review` runs and D443–D445 measured (12 of 12 planted breaks caught, one real hand-written break caught,
no false alarm on 15 real Sonarr commits).

- **The change:** each edited file (the frozen tests, `.stangent/` and copied files left out) against the commit the round
  started from (the proof's test commit, or the last slice's), a new file against nothing; the fixer's edits as they are,
  uncommitted. Its added lines are numbered on the new side.
- **The reviewer** (`stangent-skill-reviewer`): Read, Grep and Glob inside the worktree only (never `.stangent/` or
  `.git/`), the read-only hook on, 20 turns, at most $0.30 and never more than what's left of the ticket's (or slice's)
  cap; always Sonnet 5.5 at medium effort, as measured (`--model`/`--effort` set the fixer only).
- **Code's check:** a finding is kept only when its rule is quoted word for word (whitespace, backticks and asterisks
  aside, at least 20 characters) from one rule file and its `at` is a line the change adds holding the quoted code (at
  least 12 characters). A finding that fails is dropped and listed (D111); the reviewer gets one retry with what was wrong.
- **The consequence:** a kept finding fails the check. Its output names each rule, its file, `path:line`, the line and
  why, and says who judged and what code checked; it goes to the fixer as its retry's failure, like any check's.
- **Skipped** (reported in the checks table and the report's standards section): no committed rule files, or a change that
  adds no line. **Not checked**, never passed: a change over 60,000 characters, a reviewer with no answer that passes
  code's check after its retry, a reviewer call that failed (an outage, no login: the ticket ends as it would and the
  batch goes on), or nothing left of the cap for the call. **Failed by code, with no review:** the fix edited or added a
  rule file (a standing file, `DESIGN.md`, anything under `.claude/skills/`), which would have it judged by its own words.

The reviewer's input and answers are in `.stangent/fix/<KEY>/standards/` (the last review's), its transcripts beside the
fixer's, and each review's result in `agent-run.json`'s `standards` (round, slice, rule files, kept findings, dropped
ones).

## Playwright bugs: the browser specs near the change (D425)

A Playwright target has no full run, so check 4 runs a **set**: the proof's own spec file, whole, plus every spec that
opens a screen the graph says reaches a changed point. The changed points are the plan's points and every point in an
edited file the plan names none in (a reach file); the screens are the page points an impact walk back from them reaches,
as `graph impact` lists its pages; a spec opens one when the graph's 🟡 `opens-screen` line says so, or (for specs git
ignores, as Sonarr's local `e2e/` is) when its literal `goto` matches the screen's route in `tickets.app.playwrightDir`.
Stangent's own spec folder is left out of that scan: it holds other tickets' proofs, which fail by design.

Each spec file runs against the app the repo's scripts start (`tickets.app`), in the same app session as the proof's
three runs. A spec that doesn't pass runs once more: it **fails** only if both runs fail (its tests are then new failures,
`<spec>: <title>`), it's **flaky** (a pass) if the second passes, and **not-run** if it gave no results. In the proof's
own file its test is left out (the verification's `result` judges it). If nothing in the set ran, the proof's own file
included, the other tests stay **not checked**, which fails check 4 (D352). Both runs of each spec are in
`bug-proof.json`'s `verification.specs` and the check's output. `ticket prove --verify` by hand does the same, with the
changed files taken from the proof's commit to the working tree.

A spec in the set that couldn't run while others did is named in the reason, not failed (D425 (3)'s wording). No baseline
of failing specs is kept for Playwright: a spec failing twice that already failed before the fix fails check 4, and the
developer reads it. For Sonarr, `fix.localFiles` lists the `.stangent-app/` scripts and `e2e/`'s setup (both untracked there; not
`e2e/stangent/`, other tickets' proofs, nor `.stangent-app/data`), or the worktree can't build or run the app. `fix start
--replace` takes `--base <the proof's commit>` too.

## Features, test-first (D426)

A feature has no bug proof; its proof is **acceptance tests, written first**, approved by a developer, then frozen.

```
plugin/scripts/feature-run.sh --tests --max-cost 2 SHOP-2     # the test writer, then code's checks
/stangent:feature SHOP-2                                       # the developer reads and approves them, in their session
stangent feature slices SHOP-2
plugin/scripts/fix-run.sh --feature --max-cost 10 SHOP-2       # slice by slice on stangent/feature-SHOP-2
plugin/scripts/feature-run.sh --fsd --max-cost 1 SHOP-2        # the FSD change, on the same branch
```

| command | what it does | who |
|---|---|---|
| `stangent feature tests <KEY> [--hint T]` | the test writer's input: the ticket, the bundle (its FSD sections and truth map rulings), the repo's test levels with their targets and commands | code |
| `stangent-test-writer` | writes the tests in the repo's test folders; returns them (`test-writer-output` v1) | AI, multi-turn |
| `stangent feature tests-check <KEY> --usage F` | code's checks, one retry; writes `.stangent/tickets/<KEY>/acceptance-tests.json` (`acceptance-tests` v1, `written`) | code |
| `stangent feature show <KEY> [--format md]` / `approve <KEY>` | the developer reads them and approves: `approved`, frozen (state `acceptance-tests`, a person's move only) | person |
| `stangent feature slices <KEY>` | the graph rebuilt with the tests, then the slices (`feature-slices` v1) | code |
| `stangent fix start <KEY> --feature` | branch `stangent/feature-<KEY>`, worktree `.stangent/feature/<KEY>/worktree`, the tests committed first | code |
| `stangent fix prepare` / fixer / `fix check` | per slice, as for a bug; a passing slice is committed (`feat: <KEY> slice n`) and the next prepared | code, AI |
| `stangent feature fsd <KEY>` / `stangent-feature-fsd-writer` / `feature fsd-check` | the FSD change from the approved tests, written and committed on the feature branch | code, AI |

**Levels (D426 (2)).** Each criterion's test is at the lowest level that shows it: **unit** for a rule, **integration**
for what the system does (an endpoint, saved data, a job) against the real endpoint and storage, **browser** for what
only the screen shows. The levels are the bug proof's targets (a unit target unless its project is an integration
one, Playwright as browser) plus every integration project: one listed in `fix.integrationProjects`, or with
"Integration" in its file name (Sonarr's `NzbDrone.Integration.Test`; Kavita's `API.Tests` must be listed). A repo
with none gets unit and browser tests, and the record lists the level as `missing`.

**The test writer's checks (D426 (1)).** In order: the schema; each `criterion` word for word in the ticket; when the
ticket lists its criteria (an "Acceptance criteria" heading or label with list items), every item shown by a test; each
level one the repo has and its target that level's; the file one its target runs; **no mock in an integration test file** (Moq, Sonarr's `Mocker`, NSubstitute, FakeItEasy, an in-memory database, a faked
HTTP handler, `jest.mock`, `vi.mock`, nock, msw, sinon: any of them refuses the file); a test named twice; **each
criterion tested at least twice** (D454: the ticket's own example and a close variation its words also cover, the same
rule on a neighbouring input), or its one test carrying `oneCase`, the writer's sentence saying why one case is enough,
shown to the developer (code counts; the developer judges the cases); **no existing
test or file changed** (D447 (a), D448: the same check as the bug reproducer's, `docs/tickets.md`). Then each test
runs on today's code (a browser test three times, the app started): it must **fail on an assertion in its own file**,
the same line every run. **Code takes that line and the failure's words from the run (D451)**: the writer names the test
and its criterion, never copies the line or the message (D450 lost three features to copies that didn't match). The words
are the start every run's message shares, spacing collapsed, at most 400 characters; as D95 checks a proof's words, they
must not be written in the test (a test failing on its own `Assert.Fail("…")` says nothing about what the code did).
The developer reads both as the test's "Where" and "Fails today with". A compile error is the wrong reason ("write it
against what exists today"); a pass shows nothing missing. **Guards (D477):** beside its tests the writer may list
`guards`, tests of what the ticket or the developer asks to keep working ("`/mnt/tv` is still accepted"); each must
**pass** every run on today's code (one that fails is an acceptance test; one skipped here doesn't count), quotes no
criterion, isn't counted by D454 and answers no place; at least one acceptance test is still needed. They're recorded
apart under `guards`, numbered after the tests, shown to the developer as "Guards", approved and frozen with the tests and
part of the slices' `testsHash`; the fixer gets them in its input as "must keep passing", and every slice's check 4 runs
every guard. **On the writer's last attempt (D480),** a test whose only problem is passing today is set aside, not
fatal: listed under `setAside` for the developer, its code left in the file, as long as a test is left, every listed
criterion keeps one, and it answers no place. **The writer's input shows "How this code is tested here" (D480):** the
test methods nearest the starting points in the graph, data-row tests first, with their cases, so its variations follow
the forms this code already handles. **Names are the writer's; a user's words are not (D479):** text a user reads is
asserted word for word when the ticket gives it, and asked for when it doesn't. A full run of each unit and integration target records what
already fails (the baseline, the new tests left out); a full run that gives no results fails the check, since unknown
isn't "nothing failing". The writer doesn't run browser tests itself: only the check does.

**Where the value goes (D458, D459).** The writer gets the bundle's "Where the value goes" (`docs/tickets.md`) and answers
**every place** in `places`: the test of its own that shows what the change does there, or `notNeeded`, one line on why
that place doesn't matter. Code refuses, before any test runs, a place left out, an unknown or twice-answered place,
both or neither, or a test it doesn't list. The record keeps each place with its answer; `feature show` and
`/stangent:feature` show them at approval, where a place the feature must change waved off as not needed is a change
request. **Before approval** (D463 (2)), `feature tests-check` rebuilds the graph with the new tests, as `feature slices` does,
and a **unit** test named for a place must reach it by the graph's lines, or the writer gets its retry with the place
(D462's S3: a test named for `HttpUri.ctor` that only parsed the address with `System.Uri`); `feature slices` checks it
again (`place_not_reached`); an integration or browser test reaches the code over HTTP or the screen,
which a test's lines don't follow, so "not shown" is recorded, not refused; a test the graph doesn't hold is `unknown`
(`slices.json`'s `places`). The fixer gets the places with their answers and reach. Example, D457's S3: the validator's
test answers V1 `Host`, but V13 `HttpUri.ctor`, where the URL is built from the host, needs a test of its own or a reason.

**A ticket too thin to test (D453).** When the ticket can't say what should happen (D450's S7: "Improve path validation
when handling paths from different OSes", no description), the writer answers `questions` instead of guessing: at most
3, each with its proposed answer and the ticket's words it's about (code checks the quote word for word and that no
tracked file changed). The record is `questions`, with no tests; `feature show` lists them, `feature approve` refuses,
and `feature tests` waits until the developer's answers come as `--hint` (`/stangent:feature` asks them one at a time,
"yes to all" takes the guesses); the writer then gets its questions and the answers, and writes the tests. `cannot`
stays for what no test here can show. **Or in Jira (D471):** code also writes the questions as a comment draft; a person
posts it (`stangent ticket post <KEY> feature`), the developer or PM answers in the ticket's comments (`Answer 1: …`, or
any reply), `ticket pull` reads them (`answers`), and `feature tests <KEY>` with no hint writes the tests from them, so the
confirmation lives in the ticket; the record's `answeredIn` names the comments (`docs/tickets.md`, under Pull).
**Too thin to guess (D474):** with no hint and no answers, a ticket with no "Acceptance criteria" list and under 15 words
(summary, description and comments, stangent's own posts left out) must ask: the writer is told so, and code refuses its
tests before any run, to the retry.

**Approval (D426 (1), D18).** In the developer's own Claude Code session, `/stangent:feature` shows each test (what it
shows, its level and why, where, how it fails today) and asks keep or change; changes go back to the writer as
`--hint`, and approval needs the developer's plain yes. `feature approve` refuses a test file edited since the check.
From then on the tests are frozen: the fixer may not edit them (deny rules), check 1 refuses a plan naming one, check
2 fails an edit to one, and `fix start --feature` refuses one changed since approval.

**Slices (D426 (3), D452).** **One slice per feature:** D450 measured slicing against one slice and the frozen bar kept
one (both right on the same 3 features, one slice with fewer tokens). Code puts every approved test in it, unit and
integration before browser, in the writer's order; its level is the highest of theirs (a browser test keeps check 4's
browser specs), its criterion every test's, its `target` the first test's; each test in exactly one slice (checked);
`waves` is `[[1]]`. With one slice, check 5 passes when any of the feature's tests reaches a planned point (per slice
it was any of that slice's). The slice's fixer gets the build and test commands of every target its tests run in, and check 3
builds each. The loop still runs a `slices.json` of several slices one after another (a harness can write one; two
fixers in one worktree would collide); code cuts a feature again only when a measured feature needs it (D343). Each
slice runs checks 1–5 and the standards check (on that slice's own change); check 4 for a slice: its tests and every earlier slice's pass, nothing newly fails in a full run
of each of the feature's unit and integration targets (the baseline and the acceptance tests left out), and a browser
slice's own spec files plus the specs near the change pass (D425). Each slice gets the ticket's cap (`fix.ticketUsd`),
so the feature's cap is that times the slices, the tests' cost counted once; a slice also stops at its own cap, which its standards
reviews count against. Before
each later slice's fixer, code runs that slice's tests: if an earlier slice's code already made them pass, the slice is
marked done and skipped with no AI call. `fix start --feature` refuses slices built from other tests than the approved
ones (`testsHash`); check output files are named per slice. A slice that fails after its retry stops
the feature with the branch as it is. `agent-run` v2 records the slices (bug runs still write v1).

**The FSD (D426 (4)).** After the build (`feature fsd` refuses a run that isn't `fixed`), the FSD writer drafts new or changed sentences in one section the ticket
touches, each citing the approved tests it comes from. Code checks them as `fsd write-check` does a draft: the section
is one the bundle names; each sentence one plain line (no heading, list, table, fence, marker, HTML or line break, at
most 400 characters); a replaced sentence word for word in the section, found once on one line. The edit lands in the
chapter file on the feature branch, a new sentence as a paragraph at the end of the section's own text; it's refused, and
the file put back, if any other section (but those above it) would read differently or a heading came or went. With it,
`specs/fsd/<doc>/features/<KEY>.json` (`feature-fsd` v1) records the sentences, their tests and the files carrying the
feature; both are committed on the branch (`docs: FSD for <KEY> …`). The PM approves them in the pull request; without a
`CODEOWNERS` line covering `specs/fsd/` the check warns that the approval isn't required. **Until that commit is on the
default branch** (origin's, else `main` or `master`), a ticket's truth list shows each sentence with standing `pending`,
which can't back a ticket; merged, it's `confirmed` (`ticket-bundle` v3's standing gains `pending`, its `via` gains
`section`, and an entry may carry `feature`).

The measurement (D426 (5)) isn't run: its plan and price are in `benchmark/features/plan.md`, its harness (built, D449)
in `benchmark/features/README.md`.

## Caps (D348)

Sonnet 5.5 at medium effort (`fix-run.sh`'s defaults; `--model`/`--effort` change them for one run, D351). Each fixer
call: `fix.callBudget` (30 turns, $1), and never more than what's left of `fix.ticketUsd` ($3), the proof's cost
counted. A call that stops at its cap stops the ticket (`cap-hit`). Each standards reviewer call: 20 turns and $0.30, inside
the same `fix.ticketUsd` (D446). The run's hard stop is `--max-cost` (cost-guard.sh).

```yaml
fix:
  callBudget: { usd: 1.0, turns: 30 }
  ticketUsd: 3.0
  localFiles: [global.json, .stangent-app/]   # untracked files or folders a build needs (D351, D356)
components:
  fix: true        # off: every `stangent fix` command refuses
```

## The limits

The fixer starts in the worktree with its input on stdin (it never reads stangent's folder) and may only: read and edit
inside the worktree; never `.stangent/`, `.git/`, the proof's test or a copied `stangent.yaml` (deny rules win); run
the proof target's build and test commands. Paths are absolute (D89). Its plan comes back as structured output.
Whatever it edited is committed on the branch when the ticket stops (`fix: <KEY>` when fixed, `wip: <KEY> (stopped:
…)` otherwise), so the branch holds it. `fix-run.sh` checks the developer's checkout is unchanged after the run (T.5).

## The report (D349)

`.stangent/fix/<KEY>/report.md`: why it stopped, the branch and base, what the fixer was given, the model, the cost
against the ticket's cap (fixer and reviewer calls), the plan (where · why · reaches), each check, the standards
section (the rule files, that the judgment is the reviewer's and the claim was code-checked, each review's kept and
dropped findings, or why it didn't run), the last failed check's output, and the
edited files (any outside the plan's reach marked), and after a fix, each line the fixer replaced that still appears
elsewhere in the repo ("Same code elsewhere, not changed", D360: a twin with the same flaw the test may not reach; a
note, never a failed check). `agent-run.json` holds the same as data. Stop reasons: `fixed`,
`no-failing-test`, `gave-up`, `test-disputed` (D447 (c): the fixer says the test is wrong, for a person to confirm), `cap-hit`,
`check-failed`, `in-progress`.

**Telemetry (D21).** Each `fix check` event (and each `fix standards` event, for the reviewer's call) carries its call's model, tokens and cost (so `guard_estimate "fix check"`
reads a per-call cost); the `fix report` event carries the run's model, the fixer's tokens and the number of checks,
not the cost again.

## The first measurement (D345)

`benchmark/tickets/fix_test.sh` runs both sides and `benchmark/tickets/fix_score.py` scores them. Run 2026-11-16 on
Sonarr's 12 unit-test bugs (the 5 Playwright ones can't pass check 4 yet, D356): both sides 12 of 12, the bundle for
27% more tokens; the bar failed (D357). Results in `benchmark/tickets/sonarr/fix-test/`.
