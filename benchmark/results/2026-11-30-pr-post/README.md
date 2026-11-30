# Bar 2 (D544, frozen in `benchmark/pr-review/bar2.md`, D554): posting, measured 2026-11-30

On the private scratch repo `owner/stangent-pr-scratch` (the owner's account; created with `gh repo create --private`),
PR #1 "Tax at 30%". The app: `src/App/Tax.cs`, `Orders.cs`; the tests: xUnit, `TaxTests`, `OrdersTests`. The code graph,
coverage and flows built locally at `main` before run 1 and again at the new `main` before run 4 (no flows: a class library
has no starts, so no ⚠; every line finding is a changed test expectation). Free, no AI. Files here: each run's
`stangent` output (`runN-output.json`) and GitHub's own answers read back after it (`runN-pull.json`, `-reviews.json`,
`-comments.json`), the owner's login replaced by `owner`, user ids dropped.

The runs were made with the result field named `posted`; it was renamed `github` after them (the state module's scan,
D114, keeps `posted` for lifecycles). Nothing else changed in the code between the runs and the commit.

| Run | What changed | Stangent did | GitHub after |
|---|---|---|---|
| 1 | branch `tax-thirty`: `Tax.Rate` 0.20 → 0.30 and `TaxTests.cs:10`'s assert 0.20m → 0.30m | review posted, 1 line comment | review `6106155530` COMMENTED, summary body; comment on `TaxTests.cs:10`, side RIGHT, key `test-expectation:2ac65e64e1f1` |
| 2 | push: `TaxTests.cs:16`'s assert 20m → 30m | summary edited; 1 added (`:16`), 1 already (`:10`) | the same review `6106155530`, body now "2 test expectation change(s)", head `31e1d14404`; one more COMMENTED review (`<!-- stangent:more -->`) with the one new comment; 2 comments in all |
| 3 | nothing | summary unchanged, 0 added, 2 already, no write | as after run 2 |
| 4 | `main` gains a 6-line test above both; branch rebased and force-pushed; graph rebuilt at the new `main` | summary edited (new head); 0 added, 2 already, now at `:16` and `:22` | still 2 comments; GitHub itself moved them to lines 16 and 22 (`original_line` 10 and 16) |

## Result, each part

- **(a) posts: met.** One review by Stangent after run 1, state `COMMENTED`, its body the summary (starts
  `<!-- stangent:summary -->`, no "Line comments" part); the one line finding on `tests/App.Tests/TaxTests.cs:10`, side
  RIGHT. No finding fell off the diff here, so the "moved to the summary" case wasn't met live; it's unit-tested
  (`PrPostTests.The_first_run_posts_…`).
- **(b) a second push edits the summary: met.** Run 2 changed the same review's body (id `6106155530`; the summary line, the
  count and the footer's head changed), didn't repost run 1's comment, posted the new one once. Run 3 wrote nothing.
- **(c) a line shifted by a rebase isn't reposted: met.** Run 1's finding moved from line 10 to 16 on the rebased head; its key
  matched the comment already there, so nothing was posted; 2 Stangent comments before and after.
- **(d) a fork PR is refused with a clear message: met, on saved answers, not a live fork.** Run 1's real PR answer with its
  head repo changed to `stranger/stangent-pr-scratch`, and with it removed (a deleted fork):
  `PrPostTests.Replayed_from_the_scratch_repo_a_fork_PR_is_refused` gets `fork_pr`, exit 1, "PR #1 comes from a fork
  (stranger/stangent-pr-scratch), not from owner/stangent-pr-scratch itself, so Stangent doesn't post to it. … Nothing was
  posted.", and no write call. A live fork PR needs a second GitHub account.

Run 4 is also replayed from GitHub's saved answers in the unit tests (`tests/fixtures/github/scratch/`).
