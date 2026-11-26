---
phase: 4
name: agents
status: done
consumes: { store: 1, artifact-base: 1, telemetry-event: 3, cli-conventions: 4, code-graph: 7, impact-report: 5, ticket-bundle: 3, bug-proof: 2 }
provides: { task-plan: 1, agent-run: 2, fixer-output: 1, test-writer-output: 1, acceptance-tests: 1, feature-slices: 1, feature-fsd-output: 1, feature-fsd: 1 }
---

# Phase 4 · Agents

**Grilled 2026-11-16 (D343–D349); build shape D350. Minimal loop built with fakes and fresh-checked 2026-11-16 (D351, D352), committed; D345 run 2026-11-16 on the 12 unit-test bugs: both sides fixed 12 of 12, the bundle for 27% more tokens, so it failed its bar and the fixer's default is now the ticket, the test and the finder's files (D357).**

**Status 2026-11-26: done** ([end-of-phase report](#end-of-phase-report)). Bugs: 12 of 12 green, 11 of 12 clean (D467). Features: 7 of 10 right across runs (D469), one full run of all ten not done (the owner set it aside, 2026-11-26). Left open, listed in the report: the Playwright bugs' full-run check, D447 (b) with Phase 6.

One fix agent per ticket, inside a loop run by code (D343). The agent plans and edits; code runs every check;
a failed check gives one retry, then the ticket goes back to a person. No task splitter and no parallel subagents
until a measured ticket needs them (D49: the graph's split failed its safety bar). The first thing the loop is used
for is a measurement: does the ticket bundle help a fix (D345)?

## The loop (D343, D344, D346, D347, D348)

```
stangent fix start <KEY>      worktree .stangent/fix/<KEY>/worktree, branch stangent/fix-<KEY>,  code
                              the bug proof's test committed first ("test: reproduce <KEY>")
stangent fix prepare <KEY>    the fixer's input: ticket (+ bundle unless --context ticket),        code
                              the failing test and its failure, the limits
stangent-fixer                plans (task-plan v1) and edits in the worktree                     AI, multi-turn
stangent fix check <KEY>      plan, files, build, tests, test reach; one retry with the failures  code
stangent fix report <KEY>     report.md + agent-run.json: why it stopped, each check, the branch  code
plugin/scripts/fix-run.sh     drives the above through headless Claude Code (D162); /stangent:fix calls it
```

**Test first (D346).** The minimal loop takes bugs only, and its first-step test is the bug proof's (`ticket prove`
must have `reproduced`). No reproduced proof → the report says "no failing test" and hands the plan-less ticket to the
developer. A test writer for features waits for D345's result (D350).

**The plan (D344, `task-plan` v1).** Each change: `file`, `point` (graph id at the base commit), `why` (one of: a
ticket quote, an FSD section id with a quote from the bundle, a failing test's name), and `reach` (filled by code from
`graph impact --file`, not by the agent).

**Checks, in order (D343, D346):**
1. Plan: every point exists in the base graph; every quote is word for word (`Quotes.Normalize`, as `fsd review`);
   a test name is a real test.
2. Files: every file the diff touches (base..worktree, the proof test excluded) is a planned file or in a planned
   file's reach; others are listed, and fail the check.
3. Build: the targets' build commands.
4. Tests: the proof's `--verify` logic on the worktree: `passed` required; `new-failures`, `same-failure`,
   `different-failure`, `not-compiled`, `not-run` fail.
5. Test reach: the graph rebuilt in the worktree (incremental); the proof test must be in `graph impact`'s `tests`
   group of at least one planned point. A graph that can't be rebuilt marks this "not checked", never "passed".

**Caps (D348).** Sonnet 5.5, medium effort. Each fixer call: 30 turns and at most $1, and never more than what's left
of the ticket's $3 (the proof's cost counts). The run: `--max-cost`. Hitting a cap stops the ticket: what's on the
branch stays, the report says "cap hit".

**Never:** a push, a PR, an edit outside the worktree, an edit to the proof test (a changed test fails check 4 via
`testChanged`), `.stangent/` or `.git/`.

## The first measurement (D345)

Sonarr's 17 bugs whose saved test fails before the developer's fix and passes after it (`phases/3-tickets.md`, the
D105 re-score). Base: each fix's parent. Side A: `--context ticket` (ticket, code, failing test). Side B: `--context
bundle`. Scored by code: test green, other tests green, files against the developer's fix, tokens; a fresh agent marks
each green diff clean or symptom patch (SONB-18). Bar, frozen: B ≥ A + 2 of 17 with tokens within 10%, or the same
count for ≥ 10% fewer tokens; else the fixer gets only the finder's files and the failing test. Before the run: re-check
the 17 saved tests still fail at each parent and pass at each fix (free). About $8–34, `--max-cost 35`, after
2026-11-18, the owner's OK first.

## Build steps

1. Schemas `task-plan.v1.json`, `agent-run.v1.json`; `docs/fix.md`; `fix` in `stangent.yaml`'s components.
2. `fix start`: worktree, branch, the proof test copied and committed; refuses a dirty base or a missing proof.
3. `fix prepare` / `fix check` with the five checks and one retry; `stangent-fixer` agent file and its limits.
4. `fix report`; telemetry from `agent-run` (D21).
5. `fix-run.sh` (reusing `ticket-run.sh`'s multi-turn driver and `cost-guard.sh`); `/stangent:fix`.
6. Tests with fakes (a fake Claude Code, a small .NET fixture repo with a failing test), all free.
7. Narrow fresh check (D158).
8. The D345 harness: `benchmark/tickets/fix_test.sh` + scorer, free to write; the run is paid.

## Progress

- 2026-11-16: grilled (D343–D349), plan written (D350). Next: step 1.
- 2026-11-16: **steps 1–8 built, free, fakes only** (D351, D352; `docs/fix.md`). Schemas `fixer-output` v1 (the agent's answer), `task-plan` v1, `agent-run` v1; `fix` component and `fix:` settings (`callBudget`, `ticketUsd`, `localFiles`); `stangent fix start | prepare | check | report` (`src/Stangent.Tickets/Fix/`); the `stangent-fixer` agent and its instructions; `plugin/scripts/fix-run.sh` (shares `ai-run.sh`'s new `result_with_rounds` with `ticket-run.sh`) and `/stangent:fix`; the run's stop on the state module (`fix-run`). Tests: `FixLoopTests` (23, a real git repo and worktree on `tests/fixtures/fix-shop`, a fake runner, canned graphs) and `FixRunDriverTests` (6, fake Claude Code and stangent). The fixture really compiles: its proof test fails on the bug and passes once fixed (checked by hand with `dotnet test`, not in the suite). The D345 harness `benchmark/tickets/fix_test.sh` (`recheck` free, `run` paid, `score`) and `fix_score.py` written; the scorer smoke-tested on made-up records, the harness not run. Then **step 7, the narrow fresh check** (D158; a fresh Sonnet agent, ~144K tokens): 8 faults (3 medium, 5 low), all fixed (D352): other tests must really be checked, tests are never reach, the scorer compares only bugs both sides ran and counts green only with test reach passed, exact test-name matching, the recheck's rule, the harness's stdin and stops. Build 0 warnings, 1904 of 1904 tests, `phases check` clean. **Committed 2026-11-16 (feat(fix): Phase 4's minimal fix loop).** **Next:** D345's run after 2026-11-18 (paid, asked first).
- 2026-11-16: **D345's free recheck run:** 17 of 22 reproduced bugs still qualify (the same 17 as D105; SONB-1, 2, 11, 14, 30 drop out). Its first real `fix start` found a bug the fakes hid: an untracked `stangent.yaml` or page output made the base dirty. Fixed (D353): only changed tracked files are dirt; untracked ones are named in a warning. Then the paid run's first calls (stopped after SONB-12, ~$0.20) found three more wiring faults (D354): `--agent` dropped StructuredOutput, the read-only hook refused the fixer's edits, and a proof test under an ignored folder couldn't be committed. All fixed; the run resumes with them. `89e0b16` worked on a real call (SONB-12 side A: `fixed`, the developer's one-line fix). One more (D355): a repo that git-ignores `stangent.yaml` made the stop's commit fail; fixed. A fifth (D356): the Playwright bugs' app scripts weren't in the worktree; `localFiles` now takes folders. Those 5 bugs still can't pass check 4 (no full run, D352), so D345 is scored on the 12 unit-test bugs; a full-run equivalent for e2e targets is owed.
- 2026-11-16: **D345 run** (recheck session, stangent `89e0b16`, $2.20 recorded): A (ticket) 12 of 12 for 674K tokens, B (bundle) 12 of 12 for 854K (+27%); the bar fails whatever the clean-or-symptom judging finds (D357). `fix prepare --context files` (ticket, test, the finder's files) is the default. On all 6 bugs where the developer changed several files, both sides changed one. **Next:** the fresh clean-or-symptom judging of the 24 green fixes (asked first), and a harder bug set before any context can be shown to help.
- 2026-11-16: **D345 judged** (D359, a fresh blind Sonnet agent): 9 of 12 clean on both sides; the same 3 bugs (SONB-15, 23, 24) went green with part of the bug left. Bar `failed`, as D357 said. Then **D360 built:** a fixed run's report lists the lines the fixer replaced that still appear elsewhere (would have named SONB-15's twin); `agent-run` v1's `context` now allows `files`.
- 2026-11-17 to 11-24: **built on the loop** (each in `decisions.md`): check 4's browser specs near the change (D425);
  features test-first (D426, built D427: `stangent feature …`, `fix start --feature`); the project's own instructions
  and skills to the fixer, pinned packs out (D430, D437); the style check (D431); the standards check after green
  (D442, D446); a test is never changed to make code pass (D447, D448: `testWrong`, test writers can't touch existing
  tests).
- 2026-11-24 to 11-25: **features measured** (D449 harness; D450: 3 of 10 right; fixes D451–D455, D456: 4 of 10; D457:
  5 of 10, bar 6). What's left is tests that miss what the developers meant (S3: the value goes past the field the
  ticket names).
- 2026-11-25: **where a value goes, and a second look after green** (D458–D467, branch `claude/focused-faraday-db9174`):
  the graph lists where the ticket's value goes (`stangent graph value`, the bundle's "Where the value goes"); the test
  writer answers every place; after green the fixer looks at each place its change didn't touch, every answer checked
  by code. On the 12 D345 bugs, judged blind: **11 of 12 clean** (was 10: SONB-15 fixed in both places; SONB-24 still
  misses Slack), nothing made worse on the nine already clean (D467). Features: S3 still stops at the writer's own
  design. **Next:** the two branches merged (D457 first), then the benchmark's stand-in approver given
  `/stangent:feature`'s instruction on waved-off places, and the features that missed run again (paid, asked first).
- 2026-11-25 to 11-26: **features, the losses before and after the fixer** (D468–D484, pushed to `main` as `ffa5e1e`): a
  thin ticket's questions go to Jira and the answers come back on pull (D471); a ticket under 15 words with no criteria
  must ask (D474); "still works" asks become guards (D477); code names are the team's choice, a user's words exact or
  asked for, and the benchmark adapts a key's names (D479); a test that only passes today is set aside on the last
  attempt, and the writer sees how the code is tested here (D480); the formatter puts the fix's own whitespace right
  (D481); the fixer runs the nearest existing tests before handing in (D483). S5, S7 and S10, never right before: S7
  right with names adapted (biased), S5 218 of 221 developer tests, S10 106 of 108 (D484).

## End-of-phase report

Written 2026-11-26, when the owner closed the phase ("idw do a rerun anymore, lets just move on").

### 1. What was built

**Bugs (D343–D360).** `stangent fix start | prepare | check | report` (`src/Stangent.Tickets/Fix/`), the
`stangent-fixer` agent, `plugin/scripts/fix-run.sh` and `/stangent:fix`. One fixer per bug, from the bug proof's
failing test, in its own worktree and branch `stangent/fix-<KEY>`, never pushed. Code runs every check, in order: the
plan (every point in the graph, every quote word for word), the files (only planned files or their reach), the style
check (the repo's own linters on what the fix added, D431; the formatter puts the fix's own whitespace right, D481), the
build, the tests (the failing test passes, nothing else newly fails in a full run, browser specs near a change, D425),
test reach (the test runs the changed code), then after green the second look (each place the value goes that the
change didn't touch, D461–D465) and the standards check (the repo's committed rule files, D442, D446). One retry, then
a person. The fixer gets the ticket, the failing test and the finder's files by default (D357), the repo's own
instructions and skills (D430), where the ticket's value goes (D458), and the existing tests nearest its change to run
before it hands in (D483). A test is never changed to make code pass: the fixer can only dispute one with `testWrong`,
checked by code (D447, D448).

**Features, test-first (D426–D484).** `stangent feature tests | tests-check | show | approve | slices | fsd | fsd-check`,
`fix start --feature`, `plugin/scripts/feature-run.sh` and `/stangent:feature`. The test writer turns the ticket into
acceptance tests at the lowest level that shows each criterion; code checks every quote, level and target, refuses an
integration test that mocks, and runs each test on today's code: it must fail on its own assertion (code takes the line
and the failure's words, D451), with two tests per criterion or a reason (D454), every place the value goes answered
(D458, D463). A thin ticket asks instead of guessing (D453), through Jira (D471), and a ticket under 15 words with no
criteria must (D474). "Still works" asks are guards, tests that pass today and must keep passing (D477, D481). A user's
words are exact or asked for; code names are the team's (D479). On the writer's last attempt a test that only passes
today is set aside, not fatal (D480), and the writer sees how the code is tested here (D480). The developer approves
the tests, one at a time, in their session; they're frozen. Code puts them in one slice (D452); the fixer builds until
they pass; the FSD change is drafted for the PM on the same branch.

**Contracts provided:** `task-plan` v1, `agent-run` v2, `fixer-output` v1, `test-writer-output` v1, `acceptance-tests`
v1, `feature-slices` v1, `feature-fsd-output` v1, `feature-fsd` v1 (the v1s widened in place, additive, as each
decision says). **The benchmark:** `benchmark/tickets/fix_test.sh` and `fix_score.py` for bugs (D345);
`benchmark/features/` for features (D449: sealed keys, the stand-in approver, the simulated answerer D471, the name
adapter D479, `score.py` with the frozen bars).

### 2. Benchmark results

Measured on Sonarr (bugs and nine features) and Kavita (one feature, K1), two of D6's six. First report for this phase.

| What | Measure | Result |
|---|---|---|
| Bugs, D345 set (12 unit-test bugs) | green / clean, judged blind | 12 of 12 green from the first run (D345); clean 9 of 12 (D359), then **11 of 12** with the second look (D467) |
| Does the bundle help a fix? (D345's bar) | B ≥ A + 2, tokens within 10% | **failed**: both 12 of 12, the bundle +27% tokens; the default became the finder's files (D357) |
| Features, bar 1 (D426 (5)): right by the developers' hidden tests | ≥ 6 of 10 in arm A | one run: 3 (D450), 4 (D456); **across runs 7 of 10** (D469: S2, S3, S4, S6, S8, S9, K1), the bar passed only on the combined count |
| Features, bar 2: slicing stays | A > B or as many for fewer tokens | **failed** (D450): one slice per feature by default (D452) |
| The three never right (D478–D484) | the developers' tests | S7 all pass once names are adapted (49 run, 29 Windows-only skipped; biased: simulated answers); S5 218 of 221; S10 106 of 108 |

Not measured: a single run of all ten on the final build; Kavita's other features; the four other repos.

### 3. Decisions made or changed

Grilled D343–D349, built D350–D360 (bugs) and D425–D484 (features and the loop's later checks). Changed on the way:
D345's bar failed, so the fixer's default context is the finder's files, not the bundle (D357); D450's bar 2 failed, so
one slice per feature (D452); D453 replaced `cannot` on a thin ticket with questions, and D471 sent them to Jira; D477's
"a guard answers no place" became "a guard may answer a place that doesn't change" (D481). Full entries:
`decisions.md`, D343–D484.

### 4. Known gaps

- **No single run of all ten features on the final build.** "7 of 10" combines runs on different builds; D474 moved S8
  to the biased count, so one full run could score lower. The owner set it aside (2026-11-26).
- **S5, S7, S10 not right by the key, unbiased.** S5's writer tests one shape though shown the code's other forms; S7
  is right only with its names adapted and with simulated answers; S10's last two developer cases fail.
- **The Playwright bugs' full-run check (D352, D356):** check 4's "nothing else newly fails" has no full-run equivalent
  for browser targets; the five e2e bugs of D345's set aren't scored.
- **D447 (b):** a changed expected value in an existing test flagged for a senior waits for Phase 6's PR review.
- **The stand-in approver and the simulated answerer are the benchmark's, not people:** what a real developer approves,
  or a real PM answers, is unmeasured.
- **Blind spots:** two apps, both C# backends with a React or Angular frontend; one model (Sonnet 5.5, medium effort).

### 5. Impact on other phases

Phase 4 widened `ticket-bundle` v3 in place (D458's `valuePath`; readers: the fixer, the feature test writer, the bug
reproducer through the bundle's Markdown, D345's harness), checked when built. Its own contracts are consumed by no
other phase yet. It now consumes the current versions of `cli-conventions` (v4), `telemetry-event` (v3), `code-graph`
(v7), `ticket-bundle` (v3) and `bug-proof` (v2): its code was last changed after each of those bumps, reads none of the
fields they removed (the envelope's `components`), and its tests pass on them (2149 of 2149, 2026-11-26).

### 6. Follow-ups

- **Phase 6 (PR):** D447 (b), the flag on a changed expected value; the standards check (D442) and the second look's
  report as inputs to the senior's review.
- **Phase 5 (Testing):** to be grilled first. Much of it may now live here (acceptance tests, guards, the nearest
  existing tests, D480, D483), and 2c's requirement ids are cut (D342).
- **When asked, paid:** one full run of the ten features on the final build (about $6–10); the Playwright full-run
  check, then D345's five e2e bugs.

