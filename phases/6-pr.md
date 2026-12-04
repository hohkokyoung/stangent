---
phase: 6
name: pr
status: done
consumes: { store: 1, cli-conventions: 4, code-graph: 7, impact-report: 5, flows: 9, areas: 1, test-map: 2, test-pick: 1, rulings: 2, truth-map: 3, agent-run: 2 }
provides: { pr-review: 1 }
---

# Phase 6: the PR review for seniors

**Grilled 2026-11-29 (D539–D545).** Status: layer 1 built (D546, `stangent pr review`, `docs/pr.md`); bar 1 (a) met 57/57, (b) met 0/155 wrong after D548's fixes, (c) ⚠ 30/30 and rulings 5/5 but dependents 29/30 after D549's one fix: not met; the owner kept the dependents unconfirmed and had the root cause fixed in the TypeScript extractor (D551). Layer 2 built (D555, `--pr <n> --post`); bar 2 frozen (D554) and met (D556) on the private `stangent-pr-scratch`, the fork refusal on saved answers. Layer 3 built (D557: `--max-cost`, the AI standards check against the base's committed rule files, split by folder); bar 3 frozen (D558) and met (D559: 10 of 12 plants caught, 1 of 11 findings false, $1.72 on Sonarr); its one product miss, a call budget rounded up, fixed at the root for every step. Layer 4's first read failed (D560: the review says where a change lands, never what it does); the fix is built (D561: `stangent-change-explainer` and `pr explain-check`, an AI before → after section checked by code, run before the rules check under the same cap; the review in plain words, what changed first, setup notes last), fresh-checked (three fixes); bar 4's retry posted on scratch #3, #4 and #5, reposted after two wording fixes ($0.39 in all); bar 4 met (D562, the owner's read); a senior's read calls about half of each review noise, the cleanup and a risk ranking decided and built (D563, fresh-checked); reposted on #3–#5 with severity markers ($0.32); then D564 built with D565–D567 (one map of `main` as it is now with each PR laid on top; other open PRs on the same code; the PM's rulings checked by the explainer, a broken one listed first), each fresh-checked, tested on Kavita ($0.10); next the reposts, the owner's and a senior's read and the end-of-phase report. **Reviewed against `flows` 9 on 2026-12-04 (D608)**, status back to done; **D609:** "To run" reads the pick as `ci tests` does, so with no coverage it names the classes CI runs (the fork trial's "not known" against 263 classes).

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

## End-of-phase report

Written 2026-12-02, after the owner's read of the table reviews ("looks good", D571) and a senior's read (D572, D573).
Every layer is built and past its bar or settled by the owner. Updated 2026-12-03 with D574, the last step: a blind second
reader and a "prove it" check on the risks. **Closed 2026-12-03 by the owner (D575: "Yes, close it"):** D574's misses (#4 on
the bar's words, P10 unmeasured, P01–P10 not re-run after the fix) are known gaps below, not conditions of closing.

### 1. What was built

**Layer 1, the review by code (D546–D551).** `stangent pr review --base <branch> [--head <ref>]`, contract `pr-review`
v1 (JSON) and `--format md`: what the change touches (areas and flows), its impact (direct callers, ✅ proven or 🟡
guessed; where a changed value goes; the PM's rulings it touches), the tests (`tests pick`'s choice; ⚠ on a changed path
of a critical flow no test checks), flags on changed test expectations (D447), the repo's linters, the fix agent's run.

**Layer 2, posting (D554–D556).** `--pr <n> --post` through the developer's own `gh`: one COMMENT review, the summary
edited in place on a re-run, line comments keyed so none is posted twice, a fork PR refused.

**Layer 3, the rules check (D557–D559).** With `--max-cost`, `stangent-skill-reviewer` checks the change against the
base's committed rule files, split by folder; `pr review-check` keeps a finding only when it quotes a rule word for word on
an added line.

**Layer 4, what changed and what's risky (D560–D563).** `stangent-change-explainer` writes before → after and risks rated
`data` / `broken` / `cosmetic` with who notices (`change-explainer-output` v3; v1, v2 kept), every item citing a changed
line, checked by `pr explain-check`; same cap, run first. `plugin/scripts/pr-review-run.sh` drives both AI steps.

**Safe before merge (D564–D567).** One map, of `main` as it is now (`PrMap`: a checkout outside the repo,
`~/.stangent/maps/`, moved forward when `main` moves, the PR laid on top as a diff, never in it); a ⚠ only when `main`
changed the PR's own files (`staleInputs`); other open PRs on the same code, named only in this review, read when posting
(`PrOthers`, `otherPrs`); the PM's rulings the change touches given to the explainer, a "goes against" line quoted word for
word and on a changed line, listed first (⚖️, `explain.rules`).

**How it reads (D569–D573).** A short top line (count and the worst); **What changed** and **What could break** as
tables; every cited line a link into the PR's diff (`citeSides`, `diffLink`); a Tests line; the tool's own context in a
closed "How this review was made" box. Docs: `docs/pr.md`.

**Risks read twice and proven (D574).** After the explanation, `stangent-risk-reader` reads the same input blind and writes
its own risks; code pairs the two lists by the lines they cite; `stangent-risk-prover` answers each risk named by one reader,
rated differently, or rated 🔴/🟠 by both, as confirmed (its own rating), wrong or can't tell, every quote checked word for
word at its line. Sure risks first, each row saying who found it; ruled-out ones in the closed box. One cap, one driver
(`pr read-check`, `pr prove-check`).

### 2. Benchmark results

Measured on Sonarr and Kavita only (no PM rulings or rankings on Sonarr; Kavita has the PM's rulings).

| Bar | Result |
|---|---|
| 1 (D546–D551) | (a) 57/57; (b) 0/155 wrong after D548; (c) ⚠ 30/30, rulings 5/5, direct callers 29/30, kept unconfirmed, root cause fixed in the TypeScript extractor (D551) |
| 2 (D554, D556) | met on the private `stangent-pr-scratch`: posts, edits, a rebase reposts nothing; fork refused on saved answers |
| 3 (D558, D559) | 10 of 12 planted rule breaks caught, 1 of 11 findings false, $1.72 on Sonarr |
| 4 (D560–D562) | failed first ("says where, not what"); met on the retry: the owner can say what each PR changes and what's risky |
| D564 on Kavita | the PM's password rule broken: caught (⚖️ first); a log-only change: clean; the Want to Read rule broken: missed, its job flow stopped at an interface (fixed by D568, not re-run); $0.10 |
| Reads | the owner: "looks good" (D571); a senior: the layout and What changed help, the risks' severity isn't reliable yet (D572) |
| D574 | scratch #3 (the Deleted bug ≥ 🟠) and #5 (null series "not new") met; #4 not on the bar's words (its 🔴 now ⚪, confirmed as a narrower claim); bar 3's P01–P09: 9 risks ruled out, none real; P10 unmeasured; $2.63 |

The map: Sonarr 93 s the first time, 70–78 s when `main` moved 1 to 89 commits, 8 s reused; Kavita 174 s the first time.
Reposts of scratch #3–#5 cost $0.11–$0.25 each round.

### 3. Decisions made or changed

D539–D574 in [`decisions.md`](../decisions.md). Changed on the way: D564 (1) by D565 (one map of `main` now, not one per
starting point); D569 (2) and D570 by D573 (the tool's context in the closed box).

### 4. Known gaps

- **The AI's risk severity is better, not settled** (D572, D574): with the second reader and the check, #3's bug ends 🟠 and
  #5's false risk is ruled out, but #4's risk came back worded differently and was confirmed at ⚪, not ruled out; the
  wording and ratings vary between runs. Bar 3's P10 is unmeasured and P01–P10 weren't re-run after the fix.
- **The rules check comes last on the one cap** (D574's fresh check): the three AI steps before it can leave it nothing on a
  small cap; size the cap for four steps.
- **The PM's rules on background jobs** reach the explainer now that D568 is merged here (2026-12-03); the Kavita Want to
  Read plant is not re-run.
- **Other open PRs** were never compared against real overlapping PRs: the scratch PRs each have their own base. Their
  reading is tested on saved GitHub answers.
- **⚖️ never posted**: tested locally on Kavita; Sonarr has no rulings.
- Text-guessed calls match a same-named method on another type (marked guessed); a method added just after another's last
  line reads as a change to that one (layer 1).
- One run folder per repo: reviewing several PRs in turn on one machine pays again (CI, one checkout per PR, doesn't).
- The map's real build path (`graph build`, `flows build` in the checkout) is tested only on the benches; a `global.json`
  above a stangent root below the git top isn't carried in.
- The benches' coverage was recorded at a later Sonarr commit, so "To run" is unsure there (said in the box).

### 5. Impact on other phases

`pr-review` stays v1: new fields only (`staleInputs`, `reviewedAgainst`, `otherPrs`, `citeSides`, `diffLink`,
`explain.rules`; D574: `secondRead`, `proof`, `explain.ruledOut`, and `found`, `check`, `id`, `ratings` on each risk).
`change-explainer-output` v3, `risk-reader-output` v1 and `risk-prover-output` v1 are Phase 6's own. No other phase consumes `pr-review` yet; Phase 7 will.
`stangent phases check`: Phase 6 consumes no stale contract.

### 6. Follow-ups

- **Phase 7 (CI):** the review on every push; the map built and cached on each merge to `main` and open PRs reviewed again;
  the picked tests run per PR; GitHub's merge queue or "require branches to be up to date" (D564, D565).
- **Grading the AI's risks further:** a larger set of PRs with known real bugs than #3–#5 (D573 (2)); D574's second reader and
  check are the first measured step.
- **Re-run the Kavita Want to Read plant** now that D568 is merged (a small paid run, cap asked first).
- Later (`improvements.md`): AI-written regression tests for behaviours a shared change affects.
