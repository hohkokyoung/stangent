---
description: Build a feature test-first (Phase 4, D426): acceptance tests written and checked, approved here by you, then built in slices on its own branch, the FSD change drafted for the PM. Never pushes.
argument-hint: "<KEY>"
allowed-tools: Bash(*feature-run.sh:*), Bash(*fix-run.sh:*), Bash(stangent feature show:*), Bash(stangent feature approve:*), Bash(stangent feature slices:*), Bash(stangent fix report:*), Read
---

Build one Jira feature with stangent, test-first (D426). Code runs every check; the drivers run the agents headless with
the model, effort and caps stangent sets. **You are the developer's session: the approval of the acceptance tests is
theirs, asked here, one test at a time** (D18: code can't tell whether the tests capture what was wanted). Never write
or edit the tests or the code yourself, never approve for the developer, never push, open a pull request or merge.

`$ARGUMENTS` is a ticket key. It needs a bundle (`/stangent:ticket <KEY>`); a bug goes through `/stangent:fix` instead.

1. **The acceptance tests.** If `stangent feature show <KEY>` says there are none, or the developer asks for changes,
   say the cost first (the test writer: 30 turns and $1, one retry), ask for the run's cap if `STANGENT_MAX_COST` isn't
   set, then run:

   ```bash
   ${CLAUDE_PLUGIN_ROOT}/scripts/feature-run.sh --tests --max-cost "$STANGENT_MAX_COST" <KEY>
   ```

   With the developer's change requests, add `--hint "<their words>"`.

   **Questions instead of tests (D453).** If `stangent feature show <KEY> --format md` lists the test writer's questions
   (the ticket was too thin to test), ask the developer each one in plain words with the writer's proposed answer, and
   offer "yes to all". Run step 1 again with their answers as the hint, numbered as the questions are
   (`--hint "1. yes. 2. no, only absolute paths. 3. yes"`). Never answer for them.
   Or, when the answer belongs to the PM or someone else on the ticket (D471): code has already written the questions as
   a comment draft (`.stangent/tickets/<KEY>/drafts/feature-*.md`); show it, and on the developer's yes run
   `stangent ticket post <KEY> feature`. Their replies in the ticket's comments (`Answer 1: …`, or any reply) come back
   on `stangent ticket pull <KEY>` (its `answers`); once it says `answered`, run step 1 again with no hint.
2. **The approval, in this chat.** Show `stangent feature show <KEY> --format md` one test at a time: the criterion it
   shows, its level and why, the file and assertion, and how it fails today. Ask: keep it, or what should change?
   Point out a level that looks higher than needed (a browser test for a rule), a criterion with no test, and a
   criterion's one test with its reason (D454: each criterion gets its example and a close variation, or a reason).
   **Then where the value goes (D458):** show the "Where the value goes" list, each place the graph says the ticket's
   value may reach with the writer's answer (the test that shows it, or why it doesn't matter). Ask whether any place the
   feature must change is waved off as not needed (example: the host's validator has a test, but the code that builds
   the URL from the host is "not needed"). Such a place is a change request: back to step 1. **Guards (D477):** the
   "Guards" list holds tests of what must keep working (they pass today); show each with what it keeps, and ask the
   same keep-or-change. A developer's "make sure X still works" goes back to step 1 as a hint, and comes back a guard.
   When every
   test is kept, ask once more, plainly, "approve these N tests? They're frozen from here", and only on their yes run
   `stangent feature approve <KEY>`. Any change requested: back to step 1 with their words as the hint.
3. **The slices.** Run `stangent feature slices <KEY>` and show the slices in order (level, criterion, tests). If it
   refuses with `place_not_reached` (a unit test named for a place doesn't reach it in the graph, D458), show which, and
   go back to step 1 with the developer's words.
4. **The build.** Say the cost first: each slice gets the ticket's cap (30 turns and $1 a call, one retry, $3 a slice,
   the standards reviewer's calls of at most $0.30 included when the repo has committed rule files),
   then run:

   ```bash
   ${CLAUDE_PLUGIN_ROOT}/scripts/fix-run.sh --feature --max-cost "$STANGENT_MAX_COST" <KEY>
   ```

   Read `.stangent/feature/<KEY>/report.md` and show it: why it stopped, each slice and its checks, the branch
   `stangent/feature-<KEY>`.
5. **The FSD.** Once the build is `fixed`, offer the FSD change (about $1): `feature-run.sh --fsd --max-cost … <KEY>`.
   It lands on the same branch; the PM approves it in the pull request. If it warns that no `CODEOWNERS` line covers
   `specs/fsd/`, pass that on: without one the PM's approval isn't required.
6. The next steps are the developer's: read the diff (`git diff <base>..stangent/feature-<KEY>`), push, open the pull
   request, and ask the PM to review the FSD part.
