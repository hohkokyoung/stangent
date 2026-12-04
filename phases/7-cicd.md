---
phase: 7
name: cicd
status: done
consumes: { store: 1, cli-conventions: 4, code-graph: 7, flows: 9, test-pick: 1, pr-review: 1 }
provides: { ci-recipe: 1 }
---

# Phase 7: Stangent in CI

**Grilled 2026-12-03 (D576–D589).** Status: layers and bars agreed and frozen (D590), widened by D591–D593 (what CI keeps current). **Layer 1 built and past bar 1 (D594):** `stangent ci tests`, `ci prepare`, `ci main`, `plugin/scripts/ci-review-run.sh` (`docs/ci.md`); fresh-checked, its fixes made, a Sonarr smoke run's counts bug fixed; repos on Microsoft.Testing.Platform run their test command alone (D595). **Layer 2 written (D596):** `.github/workflows/pr.yml` and `main.yml`, `.github/actions/setup`, `plugin/scripts/ci-setup.sh`; `plugin/ci/spec.yml` removed. Fresh-checked; on `main`, tagged `v0.1.0`, fixed to `v0.1.2` by the trial (D597). **Bar 2 (D600, D601, D604):** met 8 of 8 on the fork `hohkokyoung/Sonarr`, on `v0.1.4`; (g)'s ruling and "tested by" parts unseen there. The trial's fixes: `v0.1.1`–`v0.1.4` (D597–D599, D602, D603); a flow change's saved-files PR is now 16 files, +361 −218. **Bar 3 skipped by the owner (D605):** the paid AI review in CI stays unproven on GitHub. **Bar 4 (D606):** read by me at the owner's request (not a person's approval): one bug (a blind spot ran no test) and four pages made plain, all fixed. Phase 7's bars are done; `v0.1.5` carries the fixes.

Phase 6 made a review a senior reads on the PR, but someone has to run it, and nothing runs the tests it picks. Phase 7
runs Stangent on every push and every merge, on GitHub Actions, with no person starting it. It doesn't deploy the app:
deploying stays with the team's own DevOps tooling (D577). The file keeps its old name, `7-cicd.md`.

## What happens, as a story

Alice opens PR #12 on Sonarr on Monday. Bob merges another PR on Tuesday.

1. **Monday, Alice pushes.** CI builds Stangent from the release tag the project names (D576), builds the map of `main`
   from nothing (D582), and picks the tests her change needs, read from where her branch left `main` (D586), from the map
   alone (D583). It runs those tests, not the whole suite (D578).
2. **Her tests fail.** The PR gets one line, "Tests failed on <commit>: the review runs once they pass", edited in place.
   No AI runs and nothing is spent (D579).
3. **She pushes a fix; the tests pass.** The review job builds its own map and posts the Phase 6 review, AI included,
   capped at `review.maxCost` in `stangent.yaml` ($1, D581), paid by the team's Claude login kept as a repo secret.
4. **Bob merges on Tuesday.** The merge run on `main` runs the full suite, plain (D578, D583). It reviews every open PR
   again, Alice's included, free: impact, ⚠ and other open PRs redone, the AI sections kept from her last push (D581).
   It rebuilds every saved file code makes (flows, areas, the truth map and the PM's view, the test pages, the inventory)
   and updates the one standing PR "Update Stangent's saved files to `main` at X" when any changed (D588, D591, D592).
5. **Carol's PR clashes with Bob's** without a text conflict. The merge run's full suite is red on Tuesday and names the
   test; someone fixes `main`. A team that wants this caught before the merge turns on "require branches to be up to
   date" (D589). There is no merge-queue support.
6. **Anyone can watch and retry.** Each run writes one line on its run page: what was built and how long, the tests
   picked, passed or failed, the review posted or why not, the AI spend (D584). GitHub's Re-run button is safe. A passing
   fault (network, the AI service's rate limit) is retried once. The tests job blocks; the review job is red only for
   Stangent's own faults and is never a required check.

## Layers

Each layer is fresh-checked by a separate agent before the next starts (D61, D158).

### Layer 1: `stangent ci`, one command per job, the same on a laptop (free)

The YAML stays thin (D24): every step is a command that runs the same locally.

- **`tests pick` from the merge base (D586).** Given a branch, the change is read from where it left the base, as
  `pr review` does (D555 (6)). Phase 5's command changes behaviour, not shape (`test-pick` stays v1); Phase 6 already
  reads this way.
- **`stangent ci tests --base main`:** builds the map, picks, runs the picked tests (`dotnet test` with a filter made from
  the pick's classes and graph cases; the full suite at level 3), and exits 1 when they fail. On failure, with `--pr N
  --post`, posts or edits the one failing-tests line (D579).
- **The review job, `plugin/scripts/ci-review-run.sh --base main --head SHA --pr N`** (as built: a driver, since its AI steps
  run through headless Claude Code, D60; first `stangent ci prepare`): builds the map and the flows, rebuilds the truth map from them (D591), and runs `pr review` with the repo's
  `review.maxCost`. A push whose diff from its merge base matches the one under the posted summary keeps that summary's AI
  sections and spends nothing (D581 (2)); CI keeps no state, so the AI sections are read back from the posted summary.
- **`stangent ci main`** (the full suite is the other merge job, `stangent ci tests --full`): reviews every open PR again (free part only,
  as above), rebuilds every code-made saved file and pushes branch `stangent/saved` and opens or updates one PR when any
  differ (D588, D591, D592; see "What CI keeps current" below).
- **In every `ci` command:** one summary line written to the job summary when GitHub provides one, printed otherwise
  (D584 (1)); a passing fault retried once, a real error never (D584 (3)); a Stangent fault exits with its own code so
  the review job goes red without blaming the tests (D584 (4)); two posting accounts each edit only their own summary
  (D585).

### Layer 2: the shared recipes and the first release (free)

- **Reusable workflows** in this repo: `.github/workflows/pr.yml` (tests job, then review job) and `main.yml` (the merge
  run), called by tag from a few lines in each project (D587). Inputs: the base branch, the project's own test command
  when it isn't plain `dotnet test`. Secret: the team's Claude login. A new push cancels the older run on the same PR.
  Full history is checked out (`fetch-depth: 0`) for the map's history lines (D42, D593 (5)).
- **The first release tag** on this repo (D576), moved by the person in charge.
- **`docs/ci.md`:** the few lines a project adds; the secret; the permissions the merge run needs to push a branch and
  open a PR; why a bot PR made with GitHub's built-in token starts no checks (D588's cost) and what to do; "require
  branches to be up to date" and what it catches; never make Stangent's checks required in a merge queue (D589).
- **`plugin/ci/spec.yml`** retired, its paid reference-page refresh with it (D587 (4), D593 (3)).

### Layer 3: tried for real on a public Sonarr fork (paid, asked first)

On a public fork of Sonarr on the owner's own GitHub account (D589 (4)): free Actions minutes, no client data. Forking
it is asked first. The scenarios are scripted, one PR each, so they can be run again:

- (a) a passing change; (b) a change that breaks a test; (c) a second push to (a); (d) GitHub's Re-run on (a);
- (e) Alice and Carol: two PRs, no text conflict, broken together, both merged;
- (f) an open PR after a merge; (g) two merges that change flows; (h) a Stangent fault (the map build made to fail).

### Layer 4: the owner's read of the run pages (a person approves, D18)

The owner reads the run pages and PRs from layer 3 and says whether they can tell, without asking, what happened and what
to do next.

## What CI keeps current, and what it doesn't (D591–D593)

Everything Stangent saves in a project's git, checked on 2026-12-03 against what a merge changes:

| Saved file | Made by | After a merge, CI… |
|---|---|---|
| `specs/flows/` (with `testedBy`) | code | rebuilds; `testedBy` kept while its files hash the same, else "not measured since" (D592 (2)) |
| `specs/fsd/<doc>/truth-map.json`, `specs/fsd/index.md`, `view/` | code, from rulings | rebuilds on every run (D591) |
| `specs/areas.json`, `specs/areas/<area>/page.md` | code, from `areas.yaml` | rebuilds; a new flow in no area listed for a person |
| `specs/tests/index.md`, `<area>.md`, `dev/` | code | rebuilds |
| `specs/inventory.json`, `.md` | code | rebuilds |
| `specs/tests/checked.json` (switch-off verdicts) | code, slow | keeps by fingerprint; never reruns (D593) |
| `specs/tests/words.json`, `flow-words.json`, `specs/reference/` | AI, paid | never reruns; the bot PR counts what went stale and names the command (D593) |
| `.claude/skills/`, `DESIGN.md`, `rulings.yaml`, `areas.yaml`, `answers.yaml`, `table-map.yaml`, FSD chapters | people (some drafted by AI) | leaves them; what needs a person is listed |
| `specs/trace.yaml`, `features/<KEY>.json` | frozen (D342) / the fix loop's branch | nothing |

## Bars (frozen 2026-12-03, D590)

- **Bar 1 (layer 1, local and fakes):**
  (a) a branch whose `main` moved after it left picks exactly what a pick from the merge base picks (a scratch repo);
  (b) the map-only replay still picks every broken test: Sonarr 32/32, Kavita 2/2 (`benchmark/tests-pick/maponly.py`,
  free);
  (c) failing tests start no AI call and spend $0;
  (d) a passing fault is retried once and a real error isn't (fakes);
  (e) a push with an unchanged diff from its merge base keeps the AI sections and spends $0 (fakes).
- **Bar 2 (layer 2, on the fork, AI cap `none`, free):** all of (a)–(h) behave as the story says:
  (a) tests green, review posted; (b) tests red, the one line, review job skipped; (c) and (d) the summary edited, no line
  comment posted twice; (e) the merge run red on `main`, naming a broken test; (f) the open PR re-reviewed, "Reviewed
  against `main` at" the new commit; (g) one saved-files PR, updated, never two, carrying each code-made file kind present (D591, D592), listing a ruling
  whose flow vanished, and keeping a `testedBy` saved before the merge when its files didn't change; (h) review job red, tests job green, the PR
  still mergeable.
- **Bar 3 (layer 3, on the fork, paid):** on Sonarr, median of three passing PRs, **the tests' result within 15 minutes of
  the push and the review posted within 25**; AI spent only on new pushes with passing tests: (b), (d) and (f) spend $0;
  no push over its $1 cap; **the whole trial under $6**, asked first. The times are estimates from laptop timings (map
  ~1.5 min, Stangent's build ~1 min); GitHub's runner may be slower.
- **Bar 4 (layer 4):** the owner reads three run pages and two PRs and answers "what happened, what do I do" for each
  without asking.

## Known gaps, accepted when grilled

- No app deploy (D577).
- No merge queue (D589): a clash like Alice and Carol's reaches `main` unless the team turns on "require up to date".
- Map-only picks in CI (D583): about 4× the tests a coverage pick runs (Sonarr 35.8% of the suite against 8.2%); the
  review's untested-critical ⚠ (D540) and flows' "tested by" read "not measured" in CI; "hub by share" can't fire.
- No monthly AI total (D581): 200 pushes could reach $200, likely $20–$50.
- The review job builds its own map, so the review lands a map build (1.5–3 minutes) after the tests (D582's cost).
- AI words and switch-off verdicts go stale between a team's own runs (D593): the PM sees the code's labels or "not
  measured since" until someone runs the named command.
- The bot PR made with GitHub's built-in token starts no checks (D588's cost).
- Bar 3 not run (D605): the AI review's sections, time, $1 cap and $0 reuse never tried on GitHub; fakes only.

## End-of-phase report

Written 2026-12-04. **Closed by the owner (D607: "Yes, close Phase 7")** after bar 1 and bar 2 were met, bar 3 skipped by the
owner (D605) and bar 4 read by me at the owner's request (D606). Releases: `v0.1.0`–`v0.1.5` on this repo; the trial ran on
the public fork `hohkokyoung/Sonarr`.

### 1. What was built

**Layer 1, one command per job (D586, D591–D595).** `stangent ci tests` (the tests a PR's change needs, from the map of the
base and the merge base, the project's own test command with a filter, one line on the PR edited in place; `--full` after a
merge; the full suite whenever Stangent can't pick); `stangent ci prepare` and `plugin/scripts/ci-review-run.sh` (the review
job: the map, the truth map rebuilt against fresh flows, the Phase 6 review under `review.maxCost`, AI sections kept on the
posted summary so a re-run of the same change spends $0); `stangent ci main` (after a merge: every code-made saved file
rebuilt, one standing bot PR `stangent/saved`, open PRs re-reviewed free, "tested by" kept while its code is unchanged).

**Layer 2, the shared recipes (D596).** `.github/workflows/pr.yml` (tests, then the review once they pass) and `main.yml`
(the whole suite, then `ci main --push`), called by tag; Stangent checked out at the caller's own tag (`job.workflow_sha`)
and built by `plugin/scripts/ci-setup.sh` through `.github/actions/setup`. `plugin/ci/spec.yml` removed. `docs/ci.md` says what
a project adds.

**Fixes the trial found (D597–D606).** `v0.1.1`: a fresh checkout with nothing kept failed every re-review. `v0.1.2` (D597):
`none` meant "no cap", not "free"; `pr review --free`, and CI refuses an uncapped review. `v0.1.3` (D598, D599, by the flows
session): flows write shared steps once and carry no commit. `v0.1.4` (D602, D603): steps keep a fixed id; a commit-stamp-only
rebuild opens no bot PR. `v0.1.5` (D606): a file the base changed after the branch left it is picked whole, a pick with blind
spots that reaches no test runs the full suite; "nothing ran", not "passed"; the summary line as a GitHub annotation; the
free review says why no AI ran; the bot PR names its flows.

**Contracts.** Provides `ci-recipe` 1. `test-pick` stays v1 (additive: `baseRef`, `fromMergeBase`, `wholeFile`). `flows` 9
(D598, D602; phase r3's).

### 2. Benchmark results

| Bar | Result |
|---|---|
| 1 (D594) | (a) the merge-base pick test; (b) map-only replay on this build: Sonarr 32/32 at 35.8% of the suite, Kavita 2/2; (c)–(e) on fakes. Met |
| 2 (D600, D601, D604) | 8 of 8 on the Sonarr fork: tests green in 4m48s and the free review ~10 minutes after a push; red tests named; nothing posted twice on a push, a Re-run or a merge; Alice and Carol's clash red after the merge, naming Carol's test; a Stangent fault red without blocking; one saved-files PR updated in place, a flow change's diff 16 files +361 −218 (it was ~19,600 lines). (g)'s ruling and "tested by" parts unseen there |
| 3 (D605) | skipped by the owner |
| 4 (D606) | read by me at the owner's request: one bug (a blind spot ran no test) and four unclear pages, all fixed |

Sonarr's saved flows: 184.9 MB in 3,299 files → 64.5 MB (D598, D602). CI's Linux rebuild equals the Mac's.

### 3. Decisions

D576–D607 (`decisions.md`). The grill: D576–D593; layers: D594, D596; the trial and its fixes: D595, D597–D606; closing: D607.

### 4. Known gaps

- **The paid AI review in CI never ran on GitHub (D605):** its time, the $1 cap and the $0 reuse are covered by fakes only.
- **Not seen on a real repo:** a ruling whose flow vanished and a "tested by" kept across a merge (the fork had no FSD or
  coverage); both have tests (D591, D592).
- **Microsoft.Testing.Platform repos run the full suite on every PR (D595);** `tickets.testFilter` is VSTest's syntax.
- **Map-only picks (D583):** a one-word log change picked 263 classes on Sonarr (35% of the suite).
- **Two parts disagree (D600):** the review says "Tests to run: not known" while `ci tests` picks from the same map; the merge
  run's free re-review posts on a PR whose tests are red. **Fixed 2026-12-04 (D609, D610).**
- **An inserted step identical to a later one takes its id (D604):** the bot PR shows a step moved, not added.
- **The kept AI sections' key holds line numbers:** merging `main` into a PR over the same file pays again.
- **GitHub Enterprise Server** doesn't give a recipe its own commit: the job stops and says so.
- **The bot PR made with the built-in token starts no checks (D588);** no merge queue (D589); no app deploy (D577).
- **Sonarr's own baseline:** 43 tests in 9 classes fail on GitHub's Linux runner with plain `dotnet test`; left out in the
  fork's settings only.

### 5. Impact on other phases

`flows` 9 (D598, D602): phases 5, 6, r4 and tm were marked `needs review` by the flows session; this phase reviewed itself
against it. `test-pick` v1 grew additive fields only. `pr review --free` is a new option; `pr-review` v1's shape is unchanged.

### 6. Follow-ups

- The two D600 disagreements (the review's "Tests to run" in CI; re-reviews of red PRs). Done 2026-12-04 (D609, D610).
- Picked tests on Microsoft.Testing.Platform (`improvements.md` §7).
- Phases 5, 6, r4 and tm's reviews against `flows` 9. Done 2026-12-04 (D608).
- The paid AI review in CI, first tried by a team that adds a Claude login.

