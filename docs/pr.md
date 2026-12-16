# The PR review (Phase 6)

`phases/6-pr.md` holds the plan; D539–D546, D554–D555, D557, D561, D563 and D564–D565 the decisions. Layers 1–3 are built: the review by
code, posting it to the GitHub PR, and the AI standards check under a cost cap. Layer 4's fix (D561) adds what the change
does, before → after, explained by AI under the same cap, and writes the whole review in plain words. D574 adds a blind
second reader of the risks, the two lists compared by code, and a "prove it" check on the ones they disagree on.

```bash
stangent pr review --base main                    # the working tree against main (untracked files included)
stangent pr review --base main --head HEAD        # two commits
stangent pr review --base main --format md        # the summary comment and the line comments as Markdown
```

The change is read from where the head left the base (their merge base), as GitHub's PR diff does, so a base that moved on
since doesn't show its own new commits as the change (D555 (6)). With no merge base, as in a shallow clone, the review reads
from the base's tip and says so under `stale`. Free, no AI, nothing posted, never blocks. It points at risk; it never says
whether the code is right.

**One map, of `main` as it is now (D565, amending D564 (1)).** `--base` names the branch the PR merges into. The review lays
the PR on the map (the code graph and the flows built from it) of that branch's tip, never on a map of where the PR started,
and never with a PR in it. Example: Alice's PR started Monday; Bob merged a new caller of her method on Tuesday; her review
on Wednesday uses Tuesday's `main`, so it lists Bob's caller, which is what merging her PR will hit. The map lives in a
checkout of the tip kept outside the repo, `~/.stangent/maps/<repo>/checkout` (`STANGENT_MAP_DIR` points elsewhere), a
detached `git worktree` with its own `.stangent/graph.sqlite` and flows; the repo's own graph is never replaced. Each review
checks the map's commit: the same tip reuses it; a tip that moved moves the checkout there and builds again, reading only the
projects that changed (`graph build`, then `flows build`). The first build starts from the repo's own graph when there is
one. Settings the tip doesn't track or the repo edited for this machine (`stangent.yaml`, `global.json`, `specs/areas.yaml`)
are copied in; the repo's top-level `node_modules` is linked. One review at a time per maps folder (a lock, held until the review ends). The map is reused only when its
graph, its flows and a stamp of the tip and the settings all match; a setting changed or reverted in the repo is put right
in the checkout and builds the map again. A stangent root below the git top is the same folder in the checkout. The PM's
decisions (rankings, rulings) and `.stangent/coverage.json` are still read from the repo. The review says "Reviewed against
`main` at X" just above the footer (`reviewedAgainst`).

**A ⚠ only when it matters (D565 (3)).** For each input made at a commit (the map, the flows, coverage), a ⚠ only when the
PR's own files differ between where the PR started and that commit (`staleInputs`: `inputs`, `commit`, `files`, `when`).
`main` moved on over them (`ahead`): "`main` changed `TrackedDownloadService.cs` since this PR started … rebase and the
review reruns". Coverage recorded before they last changed (`before`): which tests run them may be off. Made on a commit the
base doesn't hold (`elsewhere`), where rebasing can't help: no rebase advice. A commit the repo doesn't have (`unknown`).
Three files are named, then a count; the JSON keeps them all. A PR whose files `main` didn't touch gets no ⚠, however far `main` moved. After each merge the
map moves to the new `main` when the next review runs; open PRs are reviewed again by running it (Phase 7: CI on every
merge). The final "safe together" test is GitHub's: turn on "require branches to be up to date before merging" or the merge
queue in the branch's protection rules, so a PR is tested on the latest `main` before it goes in. Stangent never blocks.

**How it reads (D561 (4), D563, D569):** a reader who doesn't know Stangent's words can scan it in seconds, worst first.
The top line is the count and the worst one, its marker and first sentence: "**2 things to check.** Worst: 🔴 a failed
import deletes the file it was importing." It counts the AI's risks that aren't cosmetic, the PM's rules the change seems to
go against, critical behaviours changed with no real test, changed test expectations, rule and linter findings, spec rulings
and other open PRs on the same code; the worst is picked in that order of harm (⚖️ a PM rule, a data risk on a critical
flow, a data risk, ⚠ a critical behaviour with no real test, a broken risk on a critical flow, a broken risk, then the rest).
Under it, one ⚠ line when `main` changed the PR's own files since the code map or flows were made
(file names, and the sections it may throw off); out-of-date coverage is a note on the Tests line instead ("(may be off:
the test record is from another version of these files)", D570). Then **What changed**, a table (Before | After | Where: every cited line grouped by file name, "`Orders.cs` 3, 12";
posted, each line a link to its side of the PR's diff, D571);
**What could break**, a table (marker | Risk | Who notices | Where): ⚖️ the PM's rules, 🔀 other open PRs, 🔴 data, 🟠
broken, ⚪ cosmetic, 📄 spec rulings (the code map's callers, "Runs in: the click **Save** …", where each row comes from and a "To run"
coverage may have got wrong are in the closed box, D573); **Tests**, one line ("Added: none · To run: 9 of 6,258,
the ones that run the changed code") and any ⚠ critical behaviour with no real test and changed expectations; **Rules** only
when a linter or the rules check found something; and a closed **How this review was made** box: ⚠ Unsure details, how the
explanation went, rules checked clean, not ranked, no truth map, other open PRs not checked or none, "Reviewed against
`main` at X". One footer: "Stangent points at risk; it never says whether the code is right and never blocks." Full
sentences and every cite stay in the JSON. No decision numbers, "points in areas",
"level 2" or "blind spot" in anything posted, line comments included.

**Other open PRs on the same code (D564 (2), D566).** When posting (`--pr N --post`), the review reads the other open PRs
into the same base branch (the 30 most recently updated, their files and patches, through the same `gh` sign-in, reading
only) and lists those that change the same method as this PR, a direct caller of it, or code it calls directly (from the
map and their diffs), or add a call to it the map can't see yet (read from the added lines by name, guessed), or edit other
lines of the same file. Their lines are moved from their base (`base.sha`) to the map's commit by git first.
Calls are guessed only from added lines of app code (not tests or docs), never from a declaration or a short or common name.
A GitHub failure here leaves the section "not checked", never the review. One line each, strongest overlap, the title in a
code span: "#14 `Fix queue` also changes `RemoveCompleted`, which this PR changes: merge one, then review the other again." Nothing is posted on the other PR: its own review lists this one when it
runs. A local review (no `--pr`) says "Other open PRs not checked".

**Kept AI sections and two accounts (Phase 7, D581 (2), D585; `docs/ci.md`).** The posted summary carries its AI sections
in one hidden comment with the change's key (`changeKey`: a hash of its diff from the merge base). Posting first reads the
posting account's own summary back into `.stangent/pr/kept.json`; a review whose key matches keeps those sections (`kept`
says so) and prepares no AI step, so a Re-run or a re-review of the same change spends nothing. Each account edits only its
own summary and posts one beside another's (`github-actions[bot]` in Actions, else `gh api user`, or
`STANGENT_GITHUB_LOGIN`).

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
  edits that are tests (the code map's test files, or a test path), for "Tests added". The pick's copy keeps `graphTests`
  (D609), and "To run" reads it as `ci tests` does (`TestPick.Runs`, `docs/tests.md`): with no coverage, "N test class(es)
  the code map links to the change", the classes CI runs (the fork trial said "not known" while CI ran 263); classes
  coverage never ran are added to the count ("and N more test class(es) …"); and where CI runs the whole suite because no
  test could be tied to the change, the "not known" line says "CI runs all of them".
- **`tests.marked` (D762):** each behaviour the change itself touches whose tests a PM's ruling marks to be removed or updated (`docs/groups.md`), and whether
  the change edits any of them (`testsEdited`); none edited is a ⚠ line, so a test that checks the old behaviour isn't left behind.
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
- **`otherPrs` (D564 (2), D566):** `checkedPrs`, `checked` (how many were read), `prs` (each `number`, `title`, `draft`,
  `overlaps` strongest first: `kind` `same`/`calls`/`calledBy`/`addsCall`/`weAddCall`/`sameFile`, `theirs`, `ours`, `at`,
  `guessed`; and `words`), or `why` when not checked.
- **`staleInputs`, `reviewedAgainst` (D565):** above.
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

- **`--free` (D597):** no AI step prepared whatever the cap says; kept AI sections of the same change still shown. CI uses it
  with no Claude login.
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
- **The code check:** the answer matches `change-explainer-output.v3.json` (`changes: [{before, after, cites}]`, `risks:
  [{text, impact, who, cites}]`, before and after both present; `impact` is `data`, `broken` or `cosmetic`, and `who` one
  sentence on who notices and how, D563, checked for presence, never for truth; `rules: [{rule, quote, text, cites}]`,
  D564 (3), below; v1 and v2 are kept); every item cites at least one `path:line` the change adds or removes
  (a removed line under the file's base path when it was renamed). A cite that isn't one is trimmed from its item; an item
  left with none is dropped and said (`dropped`). Nothing checks that the words are true: the section says it's the AI's
  reading, every sentence tied to a changed line, and never whether the code is right (D438). A senior still reads the code.
- **The PM's rules (D564 (3), D567):** the explainer's input lists the PM's rulings the change touches (the review's
  `impact.rulings`, D545) that state a rule: the PM's own sentence, else the document's words the ruling keeps; not ruled,
  put off, "not a match", the document ruled wrong, or a "keep" with no PM words give none. Numbered R1, R2, …, with how the
  PM ruled and the section. The explainer lists each one the change seems to go against, quoting it and citing a changed
  line; code keeps an item only when it names a rule it was given, its quote is in that rule word for word (spacing and
  curly quotes aside), and it cites a changed line; else it is dropped and said, with the one retry. Kept ones are
  `explain.rules` and come first in **What could break**, above every 🔴: "⚖️ **Goes against the PM's rule** "…" (S-0003):
  … *(AI's reading of the PM's rules)*", and are the worst in the top line. The rules given are part of the run's key, so a
  ruling made since prepares the run again. Nothing checks that the change really goes against the rule.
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
checked, failed). `.stangent/pr/` is git-ignored with everything under `.stangent/` but the store (`stangent init`, D690).

## A second reader and "prove it" (D574)

One AI reading the risks rated them unreliably (D572: a real bug at ⚪, a probably-wrong one at 🔴, real bugs missed), so
two more AI steps run after the explanation, under the same cap, through the same driver, each prepared and checked by the
CLI as the explainer is (`PrExplain`'s engine serves all three roles: `PrExplain.Explainer`, `Reader`, `Prover`).

- **The blind second reader** (`stangent-risk-reader`, `risk-reader.md`, contract `risk-reader-output.v1`, `pr read-check`):
  the explainer's input exactly (the change both sides numbered, where it runs, the callers, the PM's rules), never the
  explainer's answer; it writes only `risks`, each with `impact`, `who` and `cites`, checked like the explainer's (a cite
  that isn't a changed line trimmed, a risk left with none dropped, one retry). Prepared by the first `pr review` after the
  explanation is done; folded as `secondRead`.
- **Compared by code (`PrRisks.Compare`):** two risks are one when one cites a line at most 3 lines (`PrRisks.Near`) from a
  line the other cites, in the same file; closest first (an exact shared line first), each risk in one pair at most. Same
  rating: **found by both**. **Sent to the check** (ids P1, P2, …): named by one reader only; by both at **any** different
  rating (the owner's pick, 2026-12-03: ⚪ against 🟠 is scratch #3's real bug); or by both as 🔴 or 🟠 (the fix attempt
  after the first measure: two readers of one input can be wrong together, #4 and #5). Only agreed ⚪ risks skip it, and a
  first reader's risk in a file the second never reached (shown unconfirmed). `secondRead.compared` counts each kind.
- **"Prove it"** (`stangent-risk-prover`, `risk-prover.md`, contract `risk-prover-output.v1`, `pr prove-check`): one call per
  part holding disputed risks (a risk goes to the part of its first cite's file; the part gets every file its risks cite).
  It sees each risk's words and lines, never who named it or how it was rated, and answers `confirmed` (with its own
  `impact`), `wrong` (a risk the old code already had is "not new", answered wrong) or `cant-tell`, quoting lines. Code checks
  every quote: one line, word for word (spacing and curly quotes made plain) at its `path:line` in the head's file (`git
  show <head>:./path`) or a line the change removes (its base-side number), at least six characters or the whole line; a
  quote that fails is trimmed; a confirmed or wrong verdict left with none is dropped (its risk stays unproven); every risk
  given needs one verdict; one retry. The disputed risks are part of the run's key. Folded as `proof`; kept answers in
  `proof.verdicts` (`risk`, `answer`, `impact`, `why`, `quotes`), unanswered ids in `proof.unanswered`.
- **The merged list (`PrRisks.Apply`):** once the second reading is in, `explain.risks` is every pair's risk (the first
  reader's words when both named it, every line either cited), each with `found` (`both`, `first`, `second`) and, when
  disputed, `id` and `check`: `confirmed` (the check's rating), `cant-tell` or `not-checked` (shown at the higher of two
  ratings, with `ratings`); `checkWhy`, `checkQuotes`. A risk the check proved wrong moves to `explain.ruledOut`. Until the
  second reader's risks are in, `explain.risks` is the explainer's as before.
- **In the review:** sure risks (found by both, confirmed, or with no second reading) come before unconfirmed ones, each
  kind worst first; a row says *(both readers)*, *(confirmed by a check: how it breaks)* or *(unconfirmed: … )*; the top
  line's worst is a sure one when there is one, else it says "(unconfirmed)". The closed box says how the second reading
  went, what the check found, and each ruled-out risk with why and its lines.
- **Money and order:** explain → read → prove (only when something is disputed) → the rules check; each step's spending
  counts against the one cap (`PrExplain.SpentOn` sums the three for the rules check, and each counts the others and the
  rules check's). The driver asks `pr review` again after each step's check, once per step, and stops (exit 125) if a step
  is handed out again after its own check. Runs in `.stangent/pr/read-history.jsonl` (`pr-read-run`) and
  `prove-history.jsonl` (`pr-prove-run`).
- **Measured (D574, `benchmark/results/2026-12-03-pr-second-read/`):** scratch #3 and #5 met, #4 not on the bar's words (its
  🔴 now ⚪, confirmed as a narrower claim); bar 3's planted PRs P01–P09 ruled out 9 risks, none real; P10 unmeasured. Size
  the cap for four AI steps: a $0.30 share was too small for a two-part PR.
- **Cost kept:** about two more calls per PR; a check can still be wrong, so a wrong verdict needs a quote that holds, and
  the ruled-out risks stay visible in the box.

## Bar 1 (D544, D546)

`benchmark/pr-review/README.md` and `bar1.py`: (a) planted test-expectation changes, 57 of 57 flagged (Sonarr 30, Kavita
27); (b) 20 real Sonarr test-editing commits undone on the base, 9 of 163 flags wrong, 0 of 155 after D548's fixes (Kavita's
history isn't on disk, D547); (c) a fresh check: ⚠ 30 of 30, rulings 5 of 5, dependents 21 of 30, then 29 of 30 after
D549's fix (the miss a TypeScript graph line, fixed at its root by D551). Results in
`benchmark/results/2026-11-29-pr-review/`.
