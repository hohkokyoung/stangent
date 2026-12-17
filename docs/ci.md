# Stangent in CI (Phase 7)

Phase 7 runs Stangent on every push and every merge, on GitHub Actions, with no person starting it (D576–D593,
`phases/7-cicd.md`). It never deploys the app (D577). Each job is one `stangent ci` command, or one driver script for
the AI step (D60), and runs the same on a laptop (D24). Two shared workflows in this repo call them (layer 2, D596).

## Adding Stangent to a project

The project must already be set up for Stangent: `stangent init` run and its `stangent.yaml` committed (without it every
job stops with `not_initialised`). Then one file, `.github/workflows/stangent.yml`, naming Stangent's release tag once per job
(D576, D587):

```yaml
name: stangent
on:
  pull_request:
  push:
    branches: [main]   # with Phase 7b releases, add the release targets too (uat, …) so release-status runs after their merges
jobs:
  pr:
    if: github.event_name == 'pull_request'
    uses: hohkokyoung/stangent/.github/workflows/pr.yml@v0.1.0
    permissions: { contents: read, pull-requests: write }
    secrets: { CLAUDE_CODE_OAUTH_TOKEN: "${{ secrets.CLAUDE_CODE_OAUTH_TOKEN }}" }
    # with: { test-command: "dotnet test src/App.sln", max-cost: "1", dotnet-version: "8.0.x" }
  main:
    if: github.event_name == 'push'
    uses: hohkokyoung/stangent/.github/workflows/main.yml@v0.1.0
    permissions: { contents: write, pull-requests: write, checks: read, statuses: read }
```

- **Releases (Phase 7b, D637 (5)):** `main.yml`'s third job, `release-status`, runs `stangent release status --push --wait 30`
  after every push: each opened release's MR read, and the checks on its merge commit, into its record on the standing
  `stangent/releases` MR. It inherits the job's permissions: without `checks: read` and `statuses: read` it can't read the
  deploy and says so. `release-wait` in `with:` changes the 30 minutes. With no release waiting it ends at once.

- **The version:** the tag after `@`. Stangent's repo must be one the project's token can read: it is public. The recipe checks out Stangent at that same commit (GitHub's `job.workflow_repository`
  and `job.workflow_sha`) and builds it, about half a minute (`plugin/scripts/ci-setup.sh`, the same on a laptop). To update,
  the person in charge moves the tag in this file and tells the team (D576 (3)). GitHub Enterprise Server doesn't give a
  recipe its own commit yet: there the job stops and says so.
- **The secret:** `CLAUDE_CODE_OAUTH_TOKEN`, the team's Claude login (`claude setup-token`), as a repository secret. Without
  it the review is the free one (impact, tests, ⚠: `pr review --free`), and says no AI ran. Its cap is `review.maxCost` in
  `stangent.yaml`, or `max-cost` in `with:`, in dollars. `none` means no total cap (D126), not "free": CI refuses it, so an
  unattended push never spends without limit (D597). The AI steps also need `ai.model` and `ai.effort` in `stangent.yaml`.
- **Inputs:** `test-command` when the suite isn't plain `dotnet test` from the root (`ci.testCommand` in `stangent.yaml` does
  the same); `dotnet-version` for SDKs the tests need that the project's `global.json` doesn't name.
- **Permissions:** the PR jobs read the code and comment on the PR; the merge job pushes the branch `stangent/saved` and opens
  its PR, so it needs `contents: write`. Settings → Actions → General → "Allow GitHub Actions to create and approve pull
  requests" must be on for that PR.
- **The project's own checks** (its build, linters) stay in its own workflows; Stangent's tests job runs only the tests.
- **Make the tests job required, never the review:** in branch protection, require `pr / tests`. The review job is red only
  when Stangent itself failed and must never block a merge (D584 (4)). Stangent's own saved-files PR starts no checks (see
  "The bot PR's checks" below), so with `pr / tests` required it waits for an admin.
- **"Require branches to be up to date before merging"** (branch protection): catches Alice and Carol's clash before the
  merge, at the price of re-running tests after every merge into `main`. Without it, the merge run's full suite catches it
  after (D589). Never put Stangent's checks in a merge queue: it isn't supported.
- **What runs:** a push to a PR → `tests`, then `review` once they pass (not on a fork's or Dependabot's PR: they get no
  secret and can't post). A newer push cancels the older run. A merge → `suite` (the whole suite, each merge its own) and
  `stangent` (`ci main --push`), one at a time per branch: after quick merges an older waiting one is dropped, the newest runs.


## What runs when

Alice pushes PR #12 → **tests job** (`stangent ci tests`) → if they pass, **review job** (`plugin/scripts/ci-review-run.sh`).
Bob merges → **suite job** (`stangent ci tests --full`) and **Stangent job** (`stangent ci main --push`).

## `stangent ci tests`: the tests a PR's change needs

```bash
stangent ci tests --base origin/main --head <sha> --pr 12 --post   # in CI
stangent ci tests --base main                                       # on a laptop: the working tree, nothing posted
stangent ci tests --full                                            # every merge: the whole suite (D578, D580)
```

- Builds the map of the base (`PrMap`, the same one `pr review` uses: `STANGENT_MAP_DIR`, else `~/.stangent/maps/`) and
  picks with `tests pick` from where the branch left the base (D586). In CI there's no coverage, so the pick is from the
  map alone (D583): on Sonarr about 4× the tests a coverage pick runs (35.8% of the suite against 8.2%), every broken
  test still picked (32 of 32, `benchmark/results/2026-12-03-tests-pick-map-only/`).
- Runs `ci.testCommand` from `stangent.yaml` (default `dotnet test`; `--test-command` overrides) with
  `--filter "FullyQualifiedName~<class>.|…"` for the picked classes and the C# cases the graph reached, joined with
  `tickets.testFilter` when set: `(<repo filter>)&(<pick>)`. VSTest's filter syntax. `--results-directory .stangent/ci/trx --logger trx` is added: counts and failing
  names come from those files, since printed output is kept only to its last 20,000 characters.
- A file the base changed after the branch left it can't be placed on the map: it's taken whole, every method's tests picked (D606). A pick with blind spots that still reaches no test runs the full suite.
- The full suite instead when the pick says level 3, when the filter would pass 30,000 characters, when Stangent can't
  pick (the map didn't build, any error), or when the picked filter ran no test, whatever its exit code (a class the runner names otherwise; a build that failed is red, not rerun): its own
  fault never skips a test. A nested class is named both ways (`Outer+Inner`, `Outer.Inner`). Nothing runs when the change reaches no test. A frontend
  case the graph reached is listed under `notRun`: run it in the project's own frontend step.
- **Microsoft.Testing.Platform (D595):** when `global.json` says `"test": { "runner": "Microsoft.Testing.Platform" }`, the
  test command runs alone: no filter, no TRX logger, no `tickets.testFilter`, so the full suite on every PR. That runner takes
  neither VSTest argument (with them it runs no test and exits 5). When a project file switches it on instead, the first runs
  count no test and the command alone follows. Counts and failing names then come from its printed output.
- **The run page:** each job's one line is written to the job summary and, in Actions, as an annotation (`::notice`/`::error`, title Stangent) that every viewer sees, signed in or not (D606).
- **Failing tests** exit 1 and, with `--pr N --post`, post one comment on the PR: "Tests failed on `<commit>`: the review runs
  once they pass. Failing: …", hidden mark `<!-- stangent:tests -->`, edited in place on later runs; a pass edits it to "Tests
  passed on `<commit>`: the review follows." A pass with no such comment posts nothing. No AI runs (D579). A PR that can't
  be posted to (a fork's, GitHub down, no `gh`) still has its tests run; nothing is posted and the result says why. A GitHub
  failure while posting never changes the job's colour.
- **Retry (D584 (3)):** a restore that couldn't reach a package feed (`NU1301`, "Unable to load the service index") with no
  test run runs the command once more; failing tests never do, even beside a feed warning or when a test's own message says
  "timed out".

## `plugin/scripts/ci-review-run.sh`: the review job

```bash
plugin/scripts/ci-review-run.sh --base origin/main --head <sha> --pr 12    # the cap: review.maxCost in stangent.yaml ($1, D581)
```

1. `stangent ci prepare --base B --head H --pr N` builds the map of the base (the review reuses it), rebuilds each FSD's
   truth map against its fresh flows (D591: `fsd rulings-check` with the map's flows; the review then compares the change with
   the PM's rulings on today's steps), and reads the AI sections Stangent's own summary on the PR keeps into
   `.stangent/pr/kept.json`.
2. `pr-review-run.sh --pr N --post`: the Phase 6 review, its AI steps under the cap.
3. One summary line: posted or edited, the review's link, the AI spend.

- **Kept AI sections (D581 (2)):** the posted summary carries its AI sections (what changed, the second reading, the check,
  the rules check and its line findings) gzip'd and base64'd in one hidden comment, `<!-- stangent:kept <key> … -->`, with the
  change's key: a hash of its diff from the merge base. A review whose key matches keeps them and prepares no AI step: GitHub's
  Re-run on the same push spends $0, and so does a re-review after another PR merged. A push that changes the code makes a
  new key; one that only merges `main` in keeps it. Left out when it would push the body past GitHub's limit (24,000
  characters at most), and a cap that ran out keeps what it got.
- **Two accounts (D585):** each run finds and edits only the summary and the tests comment its own account posted
  (`gh api user`; in Actions, when that's refused, `github-actions[bot]`; or `STANGENT_GITHUB_LOGIN`, which a workflow posting
  with a GitHub App's token must set to the App's `name[bot]`), and posts a fresh one beside another account's.
- **Exit 6** when Stangent itself failed (the map didn't build, the AI step errored, a refusal): its job goes red, the
  tests' result stands, nothing blocks a merge (D584 (4)). Stopping at the cap is exit 0: the review says what it didn't reach.
- **Retry (D584 (3)):** a passing fault (HTTP 5xx or 429, a rate limit, "overloaded", a timeout, a reset connection) in
  `ci prepare` or the review is run once more; a refusal never is. GitHub calls inside `stangent` retry once the same way
  (`RetryingGitHubApi`); 404, 401, 403 and 422 never; a write (a comment, a PR) only when GitHub answered busy (5xx, 429), never
  after a timeout, when it may already be made.

## `stangent ci main`: after a merge

```bash
stangent ci main --base main --push    # in CI: needs contents: write and pull-requests: write
stangent ci main                       # on a laptop: rebuilds, lists what would change, pushes nothing
```

- **Saved files rebuilt (D588, D591, D592):** each by its own command, so they're exactly what a person running it gets,
  only those the project has: `graph build`; `flows build` (if `specs/flows/index.json`); `areas check` (if
  `specs/areas.yaml`); `fsd rulings-check <doc>` (each doc with a `rulings.yaml`); `tests map` (if `specs/tests/answers.yaml`: whether the answers still name what the app has, D791);
  `inventory` (if `specs/inventory.json`).
- **"Tested by" survives (D592 (2)):** without coverage, `flows build` keeps each scenario's saved `testedBy` while none of
  the files its lines sit on changed since the commit the saved flows were built at, and writes it as it was ("as last
  measured: its code hasn't changed since" in the Markdown); otherwise "not measured since <commit>: its code changed, and
  this run had no coverage". Without this the bot PR would wipe every "tested by" a developer's coverage run saved.
- **One PR:** with `--push`, what changed under `specs/` is committed on top of the base (a tree from the index; the
  checkout isn't touched), force-pushed to `stangent/saved`, and one PR "Update Stangent's saved files to `main` at X" is
  opened or its description updated; never two. A person merges it. A rebuild whose only change is a `"commit"` stamp (the build commit in flows' `index.json`) counts as no change (D603). When nothing differs any more, an open one is closed
  with a note. Its description counts the changes by kind and lists
  what needs a person (a new start flow in no area, from `areas check`; a ruling whose linked flow no longer exists, from
  `rulings-check`'s `flowsGone`) and what went stale that CI doesn't pay to refresh (D593): behaviours whose test-page words
  are waiting (`tests words`, free count) and flows in a PM view waiting for plain words (`fsd view`), each with the paid
  command that refreshes it. A check that needs a person never turns the run red.
- **Re-reviews (D565 (4), D581 (2)):** every open PR into the base (not a fork's, not the bot's own) is reviewed again
  against `main` as it is now and its summary edited: free, its kept AI sections used when its change is the same. One
  failing never stops the others. **Not a PR whose tests failed (D610, D579):** its tests line (`<!-- stangent:tests -->`,
  the posting account's, edited by every run with something to say) saying "Tests failed on `X`" skips it, listed in
  `reviews` with `skipped` and `testsFailed`; the run's line says "N not reviewed, their tests failed (#12)". Its next
  passing push posts the review.
- **Exit 6** when a Stangent step failed (a rebuild, the push, a re-review); 0 otherwise, whatever it found.
- **The bot PR's checks:** a PR opened with GitHub's built-in token starts no workflows, so on a repo whose `main` requires
  checks the PR waits for an admin, or the team gives the job a GitHub App's token (D588's cost).

## Known gaps

- A repo on Microsoft.Testing.Platform runs its full suite on every PR (D595): its filter is worded per test library and not
  written yet. `tickets.testFilter` is VSTest's syntax everywhere Stangent uses it.
- The kept AI sections' key is the diff from the merge base, line numbers included: merging `main` into a PR that touches the
  same file shifts them and the AI runs again. The explainer's context (flows, rulings) can move on under kept words.

## Retired

`plugin/ci/spec.yml`, the old copy-me workflow, is removed (D587 (4), D593 (3), D596): its paid refresh of reference pages
with it, and its free stale-page list (reference pages are being retired; `spec stale` still runs by hand).
