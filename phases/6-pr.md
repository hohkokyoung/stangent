---
phase: 6
name: pr
status: in progress
consumes: { store: 1, cli-conventions: 4, code-graph: 7, impact-report: 5, flows: 8, areas: 1, test-map: 2, test-pick: 1, rulings: 2, truth-map: 3, agent-run: 2 }
provides: { pr-review: 1 }
---

# Phase 6: the PR review for seniors

**Grilled 2026-11-29 (D539–D545).** Status: layer 1 built (D546, `stangent pr review`, `docs/pr.md`); bar 1 (a) met 57/57, (b) met 0/155 wrong after D548's fixes, (c) ⚠ 30/30 and rulings 5/5 but dependents 29/30 after D549's one fix: not met; the owner kept the dependents unconfirmed and had the root cause fixed in the TypeScript extractor (D551). Layer 2 built (D555, `--pr <n> --post`); bar 2 frozen (D554) and met (D556) on the private `stangent-pr-scratch`, the fork refusal on saved answers. Layer 3 built (D557: `--max-cost`, the AI standards check against the base's committed rule files, split by folder); bar 3 frozen (D558) and met (D559: 10 of 12 plants caught, 1 of 11 findings false, $1.72 on Sonarr); its one product miss, a call budget rounded up, fixed at the root for every step. Layer 4's first read failed (D560: the review says where a change lands, never what it does); the fix is built (D561: `stangent-change-explainer` and `pr explain-check`, an AI before → after section checked by code, run before the rules check under the same cap; the review in plain words, what changed first, setup notes last), fresh-checked (three fixes); bar 4's retry posted on scratch #3, #4 and #5, reposted after two wording fixes ($0.39 in all); bar 4 met (D562, the owner's read); a senior's read calls about half of each review noise, the cleanup and a risk ranking decided and built (D563, fresh-checked); reposted on #3–#5 with severity markers ($0.32); then D564 built with D565–D567 (one map of `main` as it is now with each PR laid on top; other open PRs on the same code; the PM's rulings checked by the explainer, a broken one listed first), each fresh-checked, tested on Kavita ($0.10); next the reposts, the owner's and a senior's read and the end-of-phase report.

A senior reviewing a PR sees the diff and nothing else: not which business behaviour it lands in, who else depends on
it, whether the tests that matter would notice it breaking, whether a test's expectation was bent to pass, or whether
it follows the team's written rules. Phase 6 puts those facts on the PR itself. It points at risk; it never judges
whether the code is correct, and it never blocks a PR (D438 (2)).

## What the review holds

`stangent pr review --base <ref>` builds contract `pr-review` v1 (JSON, the usual envelope) and a Markdown view
(`--format md`). With `--pr <n> --post` it posts one GitHub review in the COMMENT state (D539).

**The summary comment** (what has no single line):

1. **What the change touches:** the areas and flows its changed lines sit on (flows, areas).
2. **Impact (D545):** untouched dependents from `graph impact`, each ✅/🟡/❓ with its area and rank, grouped, at most 10
   lines then a count; where a changed field or setting's value goes (`graph value`, D458); the PM's rulings the changed
   lines touch, quoted with their FSD section (truth map), or "no rulings".
3. **Tests (D540):** the pick's level and the rule that raised it, counts, what's left out (a count, a collapsed list);
   ⚠ for each changed path of a **critical** flow that is ❌ or "runs only"; 🟡 "read, not proven" as a note; ✅ counted;
   important untested paths as plain lines; "not ranked" when there are no rankings; stale coverage or test map named.
   Phase 6 shows the pick and never runs tests (Phase 7 does).
4. **Made by Stangent's fix agent (D543):** when the commit carries `Stangent-Fix: <ticket>`, the run's checks and the
   second look's `not-same` answers, quoted from the run's report; "report not available here" without it.
5. **Rules:** "not checked by AI: no cost limit set" or "no rule files", when that's so (D542).

**Line comments** (on a line the diff adds or changes):

- **A changed test expectation (D541, D447 (b)),** in a test that existed at the base: a changed assert, a changed
  test-data row, a changed value the assert reads in the method, an assert or test deleted or newly skipped; a value read
  from outside the method flagged "may read: check".
- **⚠ untested critical path** (D540), the same as the summary's, on its line.
- **Linter and `DESIGN.md` findings** (D542 (1)), free, always.
- **Standards findings** (D542 (2), D442, D443): the AI check under `--max-cost` or `review.maxCost`, every finding
  quoting a committed rule word for word (pinned packs included, D438) and a line the diff adds, checked by code.

**Posting (D539, built D555):** the developer's `gh` sign-in or CI's `GITHUB_TOKEN`, never a stored token; the summary is
the body of Stangent's first review, and a re-run edits it in place and never posts a line finding twice (keyed by kind and
the finding's text, hidden in each comment); a finding off the PR's diff goes in the summary; a fork's PR is refused; nothing
leaves the machine without `--post`. No store of the senior's replies: a dismissed finding is a resolved GitHub thread.

Example (the GST case, D447): a PR changes `QualityParser.cs:120` and a test's `0.20m` to `0.30m`. The summary says it
lands in Series › Add series (critical), that API v3's `PUT /series` and Manual import also call the method, and that
the pick is level 2, 42 classes; ⚠ "a series already added is refused" has no test that fails if it breaks. On
`QualityParserFixture.cs:88`: "this test's expectation changed (0.20m → 0.30m): confirm the test was wrong, not the code".

## Layers

Each layer passes its bar (D544) before the next starts, with a narrow fresh check (D158); D138's cut rule: one fix
attempt on a failed bar.

| # | Layer | Output | Bar (D544, frozen) | Cost |
|---|---|---|---|---|
| 1 | The review, built by code | `stangent pr review --base`, `pr-review` v1, `--format md`; D540, D541, D542 (1), D543, D545; the fix loop's `Stangent-Fix` trailer | D541's four kinds planted into real Sonarr and Kavita commits, 100% flagged; on 20 real past commits that edit tests, ≤ 10% of flags wrong by hand check; every ⚠ and every impact link true, by a fresh check | free |
| 2 | Posting to GitHub | `--pr <n> --post` (D539) | on a private scratch repo of the owner's, made only on their yes: posts, a second push edits the summary, a line shifted by a rebase isn't reposted, a fork PR refused with a clear message | free |
| 3 | The AI standards check on PRs | D542 (2) over D443's `skills review`, big diffs split by folder | on real merged PRs with a pack pinned: ≥ 80% of planted breaks caught, ≤ 10% false findings by a blind judge (replaces D438 (3)'s with/without comparison) | ~$2–4, asked first |
| 4 | The owner's read | the posted review on 2–3 real PRs; after D560's failed first read, D561's fix: `stangent-change-explainer` (before → after and what's worth checking, every item citing a changed line, checked by `pr explain-check`) under the same `--max-cost`, and the review in plain words | unaided, the owner can say what each PR changes and what's risky | free, then a few cents a part for D561's explainer (the cap asked first) |

## Inputs from earlier phases

- **Phase 5:** `test-pick` v1 (the levels, rules, blind spots), `test-map` v2 (✅, 🟡 read, runs only, ❌), the PM's
  rankings (`tests answer`). The ⚠ joins them: the pick holds no rankings.
- **Phase 4:** `agent-run` v2 (the run report, the second look's answers), D447's rule, D443's `skills review`; the loop
  gains the `Stangent-Fix` commit trailer (additive).
- **Phase 1a / r3 / tm:** `code-graph` v7 and `graph impact`, `graph value` (D458), `flows` v7 and `areas` v1, `truth-map` v3.
- **2c is not an input** (D543 (3)): D342 cut all of it.

## Not in this phase

- An AI reviewer hunting bugs (D545; `improvements.md` §7).
- Whether a senior catches more with the review (D544: a simulated senior proves little; ~$3–5 if wanted).
- Running the picked tests, and a red check that blocks: Phase 7's CI, a team's own rule.
- Remembering the senior's replies across PRs (D539 (7)).
