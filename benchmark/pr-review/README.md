# Phase 6's PR review: bar 1 (D544)

Frozen 2026-11-29, before any run. Free, no AI except the fresh check in (c).

Clones, each with its code graph, coverage and flows built at one commit (the **base** below):
Sonarr `~/Projects/stangent-bench/sonarr-fill` (base `0bffefe7c8`), Kavita `~/Projects/stangent-bench/kavita-testmap` (its graph's commit).
Every change is a commit made in a scratch `git worktree` of the clone on top of the base, reviewed from the clone with
`stangent pr review --base <base> --head <commit>`; the worktree is removed afterwards. Nothing in the clones is committed.

## (a) Planted test-expectation changes: 100% flagged

`bar1.py plant <clone> --seed 6`: on the base's C# test files, picked by code from the graph's test methods
(shuffled with the seed), up to 5 plants of each kind per app, each alone in its own commit:

| Kind | Plant |
|---|---|
| `assert-changed` | an assert line with a number literal: the first such literal + 1 |
| `data-row-changed` | a `[TestCase(` / `[InlineData(` line: its last number literal + 1 |
| `expected-changed` | `var x = <number>;` in a test method whose own assert reads `x`: the number + 1 |
| `assert-deleted` | one assert line deleted |
| `test-deleted` | a test method's lines deleted, with the attribute lines just above it |
| `skipped` | `[Ignore("planted")]` added above a test method's attributes |

**Caught:** a flag of the planted kind on the planted file whose `at` is within the plant's new-side lines (a deletion:
within one line of where it was). **Pass: every plant caught.** Other flags on a plant's commit are reported.

## (b) Real commits: at most 10% of flags wrong

`bar1.py real <clone> --seed 6 --count 10`: first-parent commits before the base that modify (not only add) an existing
C# test file, shuffled with the seed; each is undone on the base (`git diff C C^` applied), and the first 10 per app that
apply cleanly are kept (20 in all). Every flag on them is checked by hand against the diff: wrong when the line isn't what
its kind says (an `assert-changed` that isn't an assert of a test, an `expected-changed` whose value no unchanged assert of
that test reads, a `may-read` that isn't a changed literal outside any test method or a data file beside the tests, a
`test-deleted` whose test still exists, a `skipped` that doesn't stop a test running). **Pass: wrong ≤ 10% of all flags.**
Misses on real commits aren't measured (no key); (a) measures misses.

## (c) Every ⚠ and every impact link true

On the same 20 changes, with a stand-in `specs/tests/answers.yaml` in the clone ranking **every area critical** (so every
changed untested path warns; written for the run, removed after; it tests the review's join, not a PM's ranking), one fresh
agent (Sonnet, read-only, D61) checks against the code and the flow files: each ⚠ (the path is in that flow and area, its
line or its flow's step is on a changed line or point, the flow file marks it ❌ or runs only), each listed dependent (it
calls the changed point, through an interface counts; its area holds a flow running it), each ruling touched (its link is a
touched flow, a changed point or a changed file). At most 30 ⚠ and 30 dependents, sampled with the seed, every ruling.
**Pass: all true.** About 100K tokens; no paid API call.

**Fail on any part:** D138's one fix attempt, then the same frozen run.
