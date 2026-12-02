# The PR review (Phase 6)

`phases/6-pr.md` holds the plan; D539–D546, D554–D555, D557, D561 and D563 the decisions. Layers 1–3 are built: the review by
code, posting it to the GitHub PR, and the AI standards check under a cost cap. Layer 4's fix (D561) adds what the change
does, before → after, explained by AI under the same cap, and writes the whole review in plain words.

```bash
stangent pr review --base main                    # the working tree against main (untracked files included)
stangent pr review --base main --head HEAD        # two commits
stangent pr review --base main --format md        # the summary comment and the line comments as Markdown
```

The change is read from where the head left the base (their merge base), as GitHub's PR diff does, so a base that moved on
since doesn't show its own new commits as the change (D555 (6)). The code graph, `.stangent/coverage.json` and the flows
should describe the base (with no merge base, as in a shallow clone, the review reads from the base's tip and says so
under `stale`); the review says which doesn't
(`stale`), and marks its ⚠ list unsure. Free, no AI, nothing posted, never blocks. It points at risk; it never says whether
the code is right.

**How it reads (D561 (4), D563):** a reader who doesn't know Stangent's words can follow it, worst first. The Markdown (and
the posted summary) opens with one line of what's worth checking and the worst one, tagged by source: "3 things worth
checking (2 risk(s) named by AI, 1 test expectation change(s)). Worst: a failed import deletes the file it was importing
(AI's reading: data lost or wrong)." It counts the AI's risks that aren't cosmetic, critical behaviours changed with no real
test, changed test expectations, rule findings by AI, linter findings and spec rulings; the worst is picked in that order of
harm (a data risk on a critical flow, a data risk, ⚠ a critical behaviour with no real test, a broken risk on a critical
flow, a broken risk, then the rest), never by flow counts. With nothing found: "Nothing found worth checking". Just under
it, one ⚠ line when an input was made at another commit, naming the sections it may throw off (the code map: **What could
break** and **Tests**; coverage: **Tests**; the flows: **Where it runs** and **Tests**); the details stay in the setup notes.
Then **What changed** (the explanation, or why there's none: "not explained: no cost limit set"); **Where it runs** (only
the flows the change touches itself, by name in words: "the click **Check out**", "the background job **Refresh monitored
downloads**"; the flows reaching it only through shared code as one count, with how many the PM ranked critical; "Not
placed on any flow of the app the code map knows; that doesn't mean nothing runs it" when none); **What could break** (the
AI's risks ranked, `data` then `broken`, a risk on a critical flow first within its kind, each as "**Data lost or wrong:**
… *(AI's reading)* who notices (cites)"; the spec's rulings it touches; then **Also**: cosmetic risks, the direct callers
(listed when three or fewer, else one line "N places outside this change call the changed code directly, in …"), and
callers the code map may miss; value chains and the reach count stay in the JSON); **Tests** ("Tests added: none." or
"Tests added or edited: `a`", a fact from the diff; "Tests to run: 9 of 6,258, the ones that run the changed code" when
known, "not known" going to the setup notes; the ⚠ lines; changed expectations); **Rules** only when a linter or the rules
check found something; **Setup notes** (⚠ Unsure, how the explanation went and what it dropped, linters not run, rules not
checked or checked clean, not ranked, no truth map); and one footer: "Stangent points at risk; it never says whether the
code is right and never blocks." Cites are grouped by file: (`src/App/Orders.cs:3, 12`, `src/App/Queue.cs:4`). The map should
be built from `main` only, never with a PR in it; the PR is read as a diff on top. No decision numbers, "points in areas",
"level 2" or "blind spot" in anything posted, line comments included.

## What it holds (contract `pr-review` v1)

- **`touches`:** the areas and flows the change lands in. A flow is touched when its start or a step sits inside a changed
  method or runs one (its main path), or an exit's own line or a condition's line is replaced (that exit). A start flow
  continuing into a touched shared flow is touched through it (one hop, as D410).
- **`impact` (D545):** `dependents`, the direct callers outside the change (through an interface or base method that
  dispatches to it, 🟡 and named), ✅ proven or 🟡 guessed (a frontend hook too), each with its area and rank, at most 10 then `more`; unconfirmed (`dependentsNote`: bar 1 (c) 29 of 30, D551); `unsure` (❓), changed
  points the graph may miss callers of; `reach`, everything the impact walk reaches; `values`, where a changed property,
  field or setting's value goes (`graph value`, D458); `rulings`, the PM's truth-map entries whose flow, node, file or
  screen the change touches.
- **`tests` (D540):** the pick as `tests pick` makes it (level, rules, counts, what's left out; shown, never run), then each
  changed path of a ranked flow: ⚠ `warnings` for a **critical** flow's path that is ❌ or runs only; `notes` for 🟡 read
  or not measured; `important` untested paths listed plain; ✅ counted. A shared flow takes the highest rank of the start
  flows continuing into it. With no rankings, `notRanked` says so. `testFiles` (D563): the code files the change adds or
  edits that are tests (the code map's test files, or a test path), for "Tests added".
- **`testChanges` (D541, D447 (b)):** in a test file that existed at the base, `assert-changed`, `data-row-changed`
  (`[TestCase]`, `[InlineData]`, `[DataRow]`, `TestCaseData`, object-array rows, `parametrize`, `.each`),
  `expected-changed` (a value an unchanged assert of the same test reads), `assert-deleted`, `test-deleted`, `skipped`
  (`[Ignore]`, `[Explicit]`, `Skip =`, `.skip(`, `xit(`, pytest and unittest skips), and `may-read` (a changed literal
  outside any test method, or a changed data file beside the tests). Spacing alone isn't a change; new tests are never
  flagged.
- **`linters` (D542 (1)):** the fix loop's style check (D431, D429) on the changed files, only reading, only when the files
  on disk are the head's.
- **`explain` (D561):** what the change does, before → after, and what's worth checking, by AI under a cap, below; without
  one, "not explained: no cost limit set".
- **`standards` (layer 3, D542 (2), D557):** the repo's committed rules checked by AI under a cap, below; without one,
  "rules not checked by AI: no cost limit set".
- **`fixRuns` (D543):** for each `Stangent-Fix: <KEY>` trailer in the range, the fix agent's checks and the second look's
  `not-same` answers from `.stangent/fix/<KEY>/agent-run.json`, or "report not available here".
- **`lineComments`:** each ⚠, test change, linter and standards finding at its `path:line` on the head's side, with a `key` (kind
  and the finding's text, not its line number) so a re-run never posts it twice (D539 (4)).

## Posting to the PR (layer 2, D539, D555)

```bash
stangent pr review --base main --head my-branch --pr 12 --post   # the review on PR #12, through your own `gh` sign-in
```

- **One review in the COMMENT state,** never approve or request changes. Its body is the summary: the Markdown view without
  its line-comment part, with `<!-- stangent:summary -->` hidden at the top. Each line finding is a comment on its
  `path:line` on the head side.
- **A re-run after a push edits the summary in place** (the review's body, `PUT …/reviews/<id>`) and never posts a line
  finding twice: each comment carries its key hidden in its body (`<!-- stangent:key=test-expectation:3f2a… -->`), and
  the keys are read back from the comments of Stangent's own reviews on the PR, outdated ones included (a key pasted into a
  person's comment hides nothing). The key is the finding's kind and
  text, not its line, so a line moved by a rebase or a push above it isn't posted again. The same finding on two lines takes
  `~2`, `~3` in file order. New findings go in one more COMMENT review with a one-line body pointing at the summary (GitHub
  takes line comments only inside a review). A run with nothing new posts nothing and leaves the summary as it was.
- **A line GitHub can't comment on** (not among the head-side lines of GitHub's own patch for the PR, or a file it shows no
  patch for) goes in the summary under "Not on a line of the diff", with why.
- **Refused, nothing posted:** a PR from a fork (`fork_pr`, also when the fork was deleted): a fork's code isn't the repo's
  own, and in CI its token can't write to the PR; a review of another commit than the PR's head on GitHub
  (`head_mismatch`: push first); `--post` without `--pr` or `--head`, and `--pr` without `--post` (`usage`).
- **Access:** `gh api` only, so the developer's own `gh auth login`, or in CI `GH_TOKEN`/`GITHUB_TOKEN`, which gh reads
  itself (`permissions: pull-requests: write`). Stangent never reads, asks for or stores a token. No `gh`: `gh_missing`.
- **Which repo:** CI's `GITHUB_REPOSITORY`, else the `origin` remote's github.com address. A stangent root below the git
  top gets its folder added to each path.
- The result gains `github`: the repo and PR, `summary` (`posted`, `edited` or `unchanged`), the review's link, and the
  line comments `added`, `already` there and `moved` to the summary. The GitHub calls sit behind `IGitHubApi`
  (`GitHubApi.cs`); tests answer from saved GitHub answers in `tests/fixtures/github/`.

## The AI standards check (layer 3, D542 (2), D557)

```bash
plugin/scripts/pr-review-run.sh --base main --head my-branch --max-cost 0.5             # the review, the rules checked by AI
plugin/scripts/pr-review-run.sh --base main --head my-branch --max-cost 0.5 --pr 12 --post
```

- **Only under a cap (D126):** `--max-cost` (dollars, or `none` for each call's own cap with no total), else `review.maxCost`
  in `stangent.yaml` (for CI). Without either, `standards` says "rules not checked by AI: no cost limit set" and nothing is
  spent. Also not checked, and said: no committed rule files at the base; no `--head` (the reviewer reads a commit); a change
  that adds no line.
- **The rules are the base's:** every rule file committed at the merge base (`CLAUDE.md`, `.claude/CLAUDE.md`, `AGENTS.md`,
  each `.claude/skills/<folder>/SKILL.md`, pinned packs included (D438), `DESIGN.md`), read with git. A PR is never checked
  against rules it writes itself; one that edits a rule file says so (`rulesChanged`).
- **Big changes are split by folder** into parts of at most 60,000 characters (neighbouring folders share a part while they
  fit); a single file over that is named, never cut. Each part is one reviewer call of at most $0.50, never more than what's
  left; the parts left when the cap runs out are named file by file (`notChecked`).
- **D60's three parts:** `stangent pr review --max-cost` prepares (`.stangent/pr/standards/`) and returns the reviewer's step
  as `next`; the driver runs `stangent-skill-reviewer` (Read, Grep, Glob, 20 turns) in a throwaway worktree of the head;
  `stangent pr review-check --usage <result>` keeps a finding only if its rule is quoted word for word (whitespace, backticks
  and asterisks aside, at least 20 characters) from one of the base's rule files and its line is one the change adds holding
  the quoted code (D442 (2), D443), with one retry per part, then moves to the next part. `stangent pr review` again, for the
  same change (base, head, diff and rules), folds the kept findings in as `standards` line comments, keyed by rule file, rule
  and quoted code, so posting carries them unchanged and a re-run never posts one twice. The driver does all of it and prints
  the final review.
- **Never a block:** each comment says it is the AI's reading of a committed rule, checked by code for the quote and the line,
  for a senior to decide.

`standards` holds `checked`, `ruleFiles`, `rulesFrom`, `rulesChanged`, `cap`, `parts`, `findings`, `dropped` (what the code
check dropped, and why), `notChecked`, `costUsd` and `why` (the line the summary shows).

## What changed, before → after (D561)

```bash
plugin/scripts/pr-review-run.sh --base main --head my-branch --max-cost 0.5   # explained, then the rules checked, one cap
```

- **Why:** code knows which lines changed, not what that means for a user or the business (D560), so an AI says it and code
  checks it (D18). Under the same cap as the rules check (`--max-cost`, else `review.maxCost`), and run first, so a cap that
  runs out has explained the change. Not explained, and said: no cap; no `--head` (the explainer reads a commit); no changed
  line; every changed file over 60,000 characters.
- **D60's three parts:** `stangent pr review --max-cost` prepares (`.stangent/pr/explain/`) the change from the merge base,
  both sides numbered (`+` lines by their head-side number, `-` lines by their base-side number, deleted and renamed files
  included), split by folder as the rules check is, with the code map's flows and callers in plain lines; `next` is the
  explainer's step (`check: explain-check`) while it's under way, then the rules reviewer's. The driver runs
  `stangent-change-explainer` (Read, Grep, Glob, 20 turns, at most $0.30 a part, never more than what's left) in a throwaway
  worktree of the head; `stangent pr explain-check --usage <result>` checks it. One retry per part while money is left; then
  the next part, or the files left are named (`notExplained`).
- **The code check:** the answer matches `change-explainer-output.v2.json` (`changes: [{before, after, cites}]`, `risks:
  [{text, impact, who, cites}]`, before and after both present; `impact` is `data`, `broken` or `cosmetic`, and `who` one
  sentence on who notices and how, D563, checked for presence, never for truth; v1 is kept); every item cites at least one `path:line` the change adds or removes
  (a removed line under the file's base path when it was renamed). A cite that isn't one is trimmed from its item; an item
  left with none is dropped and said (`dropped`). Nothing checks that the words are true: the section says it's the AI's
  reading, every sentence tied to a changed line, and never whether the code is right (D438). A senior still reads the code.
- **One cap:** the explanation and the rules check of the same change (base and head) count each other's spending. With
  less than a cent left, neither hands out a step: the run closes, naming the files left ("the cap ran out"). A review made
  while the explanation is under way says "Not explained yet".

- **Ranked (D563):** after the explanation is folded in, `pr review` marks each risk `onCriticalFlow` when one of its cites
  is a changed line on a flow the PM ranked critical that the change touches itself (the hunks over that flow's changed
  methods, both sides, and over its changed exit and condition lines; a shared flow takes the highest rank of the flows that
  run it). A cite carries no side, so it is read as the change shows it: a line the change adds by its head-side number,
  else a line it removes by its base-side number. The run's key holds the output contract, so a run made
  to v1 is prepared again, never folded as v2.

`explain` holds `explained`, `cap`, `parts`, `changes`, `risks` (each with `impact`, `who` and `onCriticalFlow`), `dropped`,
`notExplained`, `costUsd` and `why` (a setup note). Its own output contract, not a field on `skill-reviewer-output`, which the
fix loop shares (D446, D20). `pr-review` stays v1 (additive). Runs in `.stangent/pr/explain-history.jsonl` (`pr-explain-run`: prepared, retry,
checked, failed). `.stangent/pr/` is among the folders `stangent init` git-ignores.

## Bar 1 (D544, D546)

`benchmark/pr-review/README.md` and `bar1.py`: (a) planted test-expectation changes, 57 of 57 flagged (Sonarr 30, Kavita
27); (b) 20 real Sonarr test-editing commits undone on the base, 9 of 163 flags wrong, 0 of 155 after D548's fixes (Kavita's
history isn't on disk, D547); (c) a fresh check: ⚠ 30 of 30, rulings 5 of 5, dependents 21 of 30, then 29 of 30 after
D549's fix (the miss a TypeScript graph line, fixed at its root by D551). Results in
`benchmark/results/2026-11-29-pr-review/`.
