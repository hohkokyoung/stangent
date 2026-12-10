---
phase: 7b
name: releases
status: done
consumes: { store: 1, cli-conventions: 4, code-graph: 7, impact-report: 5, flows: 9, pr-review: 1, ci-recipe: 1, ticket-update: 1 }
provides: { release-record: 1, code-host: 1 }
---

# Phase 7b: Releases

**Grilled 2026-12-05 (D611–D629).** Status: in progress; layers and bars agreed and frozen (D630). **Layer 1 built
2026-12-05 (D631, D632):** bar 1 met (`ReleasePlanTests`), bar 1b passed (3 of 3 breaking pairs flagged,
0 false flags of 10, [report](../benchmark/results/2026-12-05-release-1b/README.md)), fresh-checked (two faults fixed).
**Layer 2 built 2026-12-05 (D633):** `release build | continue | drop`; bar 2 met (`ReleaseBuildTests`); fresh-checked (six faults fixed).
**Layer 3 built 2026-12-09 (D637):** `release open | status | jira | back-merge`, contract `code-host` v1 (GitHub), the standing
records MR, `main.yml`'s `release-status` job; bar 3's (a)–(h) met in code (`ReleaseHostTests`, GitHub and Jira faked); fresh-checked
(nine faults fixed); the live run on the Sonarr fork met (a)–(f) and (h) on 2026-12-09 (D640); (g) refused a failed deploy live, its post owed until a working Jira (D639), then met live on YouTrack on 2026-12-10 (D652):
the unmapped uat status listed and commented only, main's To do → Done moved, a second post refused. A revert as a
release of its own (D621) isn't built: a later improvement, `improvements.md` RL.2 (D641).
**Layer 4 built 2026-12-09 (D643):** `code-host` v1 on GitLab (`GitLabHost`, through the person's own `glab` sign-in; the host
from `adapters.codeHost` or `origin`, self-managed GitLab included); every layer 3 step unchanged above the contract; the
deploy read from the merge commit's job statuses; a release branch deleted on merge is put back for the promotion. Bar 4 met in
code (`ReleaseHostTests.GitLab.cs`); fresh-checked (five faults fixed); the live run on gitlab.com met (a), (b), (c) and (f) on 2026-12-09; (e) read the merge, its real pipeline results owed (D644).
**Layer 5 built 2026-12-10 (D645–D647):** `release advise | explain | rewrite | ai-check | show`, `release build --rewrite --max-cost`,
`release continue --rewrite`, the driver `plugin/scripts/release-run.sh`, the skill `/stangent:release`; agents
`stangent-release-adviser` and `stangent-release-adapter`; one cap and ledger per release; `release-record` v1 widened. Bar 5 and 5b
met in code with a fake agent (`ReleaseAiTests`, `ReleaseRunDriverTests`); bar 5b's pairs are 10 new ones (D645) and a rewrite must
pass every test, one run (D646). **Bar 5 met live 2026-12-10 (D648):** on bar 3's fork setup with a planted finding and conflict,
every kept sentence and recommendation checked again by code, $0.08 ([results](../benchmark/results/2026-12-10-release-bar5/README.md)).
**Bar 5b met live 2026-12-10 (D649):** 10 of 10 rewrites passed code's four checks on real Sonarr pairs, $1.10
([results](../benchmark/results/2026-12-10-release-5b/README.md)); two pass without really being the ticket (a stub, a comment), each
saying so: D628's known gap, seen; `improvements.md` RL.3 proposed. **Layer 6, the owner's read, 2026-12-10 (D650, D651):** the
first read stopped on noise; the release check was laid out again for the reader, fresh-checked, and read again; the owner read
item 1 right and accepted the rest without reading it: **accepted, not met as frozen**. **Phase 7b done 2026-12-10**
([report](#end-of-phase-report)).

Phase 7 runs Stangent on every push and merge, but nothing helps a team ship a chosen set of tickets from `dev` to `uat`
and then to prod. Teams do it by hand: find each ticket's commits, cherry-pick them, hope nothing a left-out ticket added is
needed, write the MR, tell Jira. Phase 7b does that from a list of Jira ticket keys, by code, and stops for a person on the
one step code can't check: a conflict. It never deploys: the team's own pipeline deploys when the release MR merges
(D577). Every release leaves a record the dashboard (Phase 8) reads (D612).

## What happens, as a story

Alice runs releases for her team. Their branches are `dev → uat → prod (main)`.

1. **Monday, Alice types `/stangent:release PROJ-12 PROJ-13 PROJ-14 to uat`** in her Claude Code session (D618, D629),
   with a cost cap or `none` (D126). At each choice below the AI recommends one, with a reason, and Alice decides.
2. **Stangent finds each ticket's commits on `dev`** (D615): the key in a commit, a merge commit's branch name, or the MR's
   title. PROJ-13 came in two MRs: both are taken. A commit naming PROJ-14 and PROJ-20 is listed, not guessed. A PROJ-12
   commit already on uat under another id (cherry-picked last week) is skipped and named: compared by change, not commit id.
3. **It checks the tickets against each other** (D620). PROJ-14 calls a method that only PROJ-15 added, and PROJ-15 isn't in
   the release: flagged ✅, "added", so PROJ-14 won't build without it. A migration of PROJ-13 numbered after one of the
   left-out PROJ-16: flagged. For each finding Alice adds the left-out ticket, holds the other back, or releases it anyway
   with a reason (D627). Releasing PROJ-14 alone, rewritten by AI onto uat's code, is offered too (D628); she holds
   PROJ-14 back, and the record keeps why. The blind spots (reflection, config, data, other services) are named every time.
4. **It builds `release/2026-12-07`** from the target (D617): a copy of prod, the tickets' commits cherry-picked in `dev`'s
   order with `-x` (D616).
5. **A conflict on PROJ-13's second commit.** The build stops (D614). Alice gets a summary: the ticket and commit, the files
   and lines, the uat commit that last changed them and its ticket. She picks "resolve by hand", fixes it, and Stangent
   carries on from there.
6. **The whole suite runs on the release branch** (D619); its result leads the release check.
7. **Stangent pushes `release/2026-12-07` and opens one MR into uat** (D613), its description the release check: tickets
   in and left out and why, flows touched, migrations, config and access changes, untested critical paths, rulings touched,
   changes on uat that `dev` lacks with a back-merge offered (D621), the AI's before → after under the cap. It never merges.
8. **Bob merges the MR.** The team's pipeline deploys uat.
9. **Later, `stangent release status`** reads the pipeline's result on the merged commit (D623) into the record, which reaches
   `dev` through one standing MR, `stangent/releases` (D625). The deploy passed: Alice says yes to the list shown, and Jira
   gets a comment and the status move (`In UAT`) for each released ticket; PROJ-14 gets a comment saying why it waited (D624).
10. **Thursday, the business approves for prod.** `stangent release --promote release/2026-12-07 --to prod`. Shared branches:
    the same branch, an MR into prod. Separate branches: `release/prod-2026-12-07` copies the tested uat branch's commits,
    never `dev`'s again, and the MR says "same changes as tested on uat" or names each that differs (D617). Its record points
    to the uat one (D623).

## Layers

Each layer is fresh-checked by a separate agent before the next starts (D61, D158).

### Layer 1: the plan, by code (free)

`stangent release plan <KEY>... --source dev --to uat [--format md]`: reads, changes nothing.

- **Each ticket's commits (D615):** keys in commit messages and trailers, merge commits' branch names, and (layer 3's code
  host) MR titles and branches with the commits each MR brought; the ticket's own commits in `dev`'s order, merge commits
  never picked. Ticket titles from Jira (Phase 3's adapter; replay works the same).
- **What the target lacks, by change:** patch ids (`git cherry`); a commit already there under another id is skipped and
  named; a ticket part-shipped is listed.
- **The dependency check (D620):** each ticket's changes laid on the code map of the source: a left-out ticket's code a
  released one needs ✅ or 🟡, each "added" (won't build without it) or "changed" (runs on the target's older version),
  with three choices (D627); every migration the target lacks, in order; commits shared by two tickets; the blind spots named.
- **Changes on the target `dev` lacks (D621).**
- **The unplaced, listed (D111):** a key found nowhere, a commit naming a ticket not in the release, a part-shipped ticket.

### Layer 2: the release branch, locally (free)

`stangent release build` (from a plan) / `release continue` / `release drop <KEY>`.

- The branch from the target (D617, `release.branches: shared | separate`), cherry-picks with `-x` (D616).
- **A conflict stops (D614):** the summary by code (ticket, commit, files and lines, the target's last commit there and its
  ticket, whether the clash is with this release, a left-out ticket or work already on the target); the four choices; a
  resumable state under `.stangent/releases/`. Nothing pushed.
- **The full suite on the branch (D619)**, the project's test command (`ci.testCommand`).
- **The release check** (Markdown, the MR's description): Phase 6's review of the branch against its target (flows,
  impact, untested critical paths, rulings) plus the release's own parts: tickets in and left out and why, migrations,
  config and access changes, the dependency findings, target-only changes, the suite's result.
- **The record (D612, contract `release-record` v1):** `specs/releases/<target>/<date>-<MR>.json` and `.md`: target, MR,
  tickets in and out with why, commits picked, services touched (D622), tests, dates, who merged, the deploy's result, the
  promoted record (D623).
- **Separate prod branches (D617):** copy the uat branch's commits; compare by change; name each difference.

### Layer 3: GitHub, Jira and the deploy's result (free)

- **The code-host layer (D613, contract `code-host` v1):** push a `release/…` branch, open or edit its MR (one per release,
  found again by a hidden key, never two), read an MR's commits, read the checks on a commit. GitHub first.
- **`stangent release status`:** each open release's MR merged or not, by whom and when; the pipeline's result on the merged
  commit (D623); the record updated; on GitHub, Phase 7's `main.yml` runs it after a merge.
- **The standing records MR** `stangent/releases` into `dev`, edited in place (D625).
- **Jira (D624):** after a passed deploy, the list of comments and status moves shown; on the person's yes, posted under
  their login through Atlassian's MCP (the transition call checked first); an unreachable status listed.
- **The back-merge MR into `dev`** on a person's yes (D621); a revert as a release of its own.

### Layer 4: GitLab (free)

The same code-host contract on GitLab merge requests and pipelines; every layer 3 step through it, nothing GitLab-only above
it.

### Layer 5: the AI steps and the skill, under a cap (paid, asked first)

- **`/stangent:release` (D629):** the plugin skill a person runs a release through; it calls `stangent release` (which
  works alone too). At each choice (a dependency finding, a conflict, a rewrite to accept) the AI reads the commits involved
  and recommends one offered choice with a one-line reason; code checks the choice is offered and every cited line exists,
  else drops it. The person picks; the record keeps the pick and the recommendation. Code does all copying, building and
  testing.

- **The words:** the release check's before → after for each ticket (D561's step, checked by code the same way) and a
  conflict's "what each side does" (D614 (4)).
- **The rewrite (D628):** a ticket released without the ticket it was built on (PROJ-14 without PROJ-15's refactor), or a
  conflict's fifth choice: `stangent-release-adapter` rewrites the change onto the target's code on a scratch copy; code
  checks it builds, the full suite passes, the ticket's own added or changed tests pass, and it touches only the ticket's
  files or where they moved from. The person sees it beside the original and accepts or rejects it; the commit, the record
  and the release check say it was rewritten.
- Both only under the release's cap; without one, the code's parts alone, no rewrite offered, and a line saying no AI ran.

### Layer 6: the owner's read (a person approves, D18)

The owner reads release MRs, a conflict summary and the records from layers 3–5. Built from it (D650): the release check laid
out for the reader (what goes, what stays and why, what to do next on top; what found nothing folded), and a record that shows
the step its release is at now.

## Bars (frozen 2026-12-05, D630)

- **Bar 1 (layer 1, a scripted scratch repo, free):** a `dev`/`uat`/`main` history with a squashed ticket, a merged MR of
  three commits, a ticket over two MRs, a key only in a branch name, a commit naming two tickets, a commit naming none, and a
  commit already on `uat` under another id. The plan picks exactly the right commits for every ticket (no wrong commit, none
  missed), skips the one already there and names it, and lists the doubtful three. Planted: a left-out ticket's method a
  released one calls, and a migration out of order; both flagged.
- **Bar 1b (the dependency check on real history, free):** 10 pairs of real Sonarr commits, B later than A on the same code,
  chosen from history by a script committed before the run. Truth: build and test B's ticket on the target without A. The
  check flags every pair whose release without A fails to build, and its false flags (flagged, but builds and passes) are
  counted and reported; at most 3 of 10.
- **Bar 2 (layer 2, the scratch repo, free):** a planted conflict stops with nothing pushed; the summary names the right
  ticket, commit, files, lines and target commit; each of the four choices works and the build carries on; every picked
  commit carries its `-x` line; the suite's result is in the release check; the record's JSON and Markdown match
  `release-record` v1. Separate branches: the prod branch copies uat's commits, and a planted different conflict fix is named
  as a difference.
- **Bar 3 (layer 3, the public Sonarr fork, free; the fork's branches set up and a Jira test project asked first):**
  (a) a release to uat opens one MR with the release check; (b) a re-run edits that MR, never a second; (c) promotion with a
  shared branch, (d) with separate branches; (e) `release status` reads a passing and a failing pipeline on the merged commit
  (a stand-in deploy workflow on the fork); (f) one records MR, updated in place; (g) Jira comments and status moves only
  after a passed deploy and the person's yes, nothing on a failed one, and an unreachable status listed; (h) a hotfix on prod
  listed and its back-merge MR opened on yes.
- **Bar 4 (layer 4, a gitlab.com copy, free):** bar 3's (a), (b), (c), (e) and (f) on GitLab.
- **Bar 5 (layer 5, paid, asked first):** on bar 3's releases, every AI sentence kept links to a changed line, checked by code
  as D561's are; every recommendation names an offered choice and cites only lines in its commits (D629); no release over
  its cap; the whole run under $2.
- **Bar 5b (the rewrite, paid, asked first):** on bar 1b's real Sonarr pairs whose later commit doesn't apply or build without
  the earlier one, the rewrite passes code's checks (build, full suite, the commit's own tests, its files) on at least 7 in
  10, and no rewrite that fails a check is offered to the person; the whole run under $5.
- **Bar 6 (layer 6):** the owner reads two release MRs, one conflict summary, two recommendations and two records, and says what is going out, what
  was held back and why, and what to do next, without asking.

## Known gaps, accepted when grilled

- No app deploy and no smoke tests (D577, D626): the team's pipeline does both; Stangent reads the result.
- An AI-rewritten commit (D628) is checked for running, not for being right: the team reads it before accepting.
- No unattended releases (D618): a person runs every release; a conflict needs them there.
- Commits that name no ticket are invisible to a release unless a person adds them (D615).
- The dependency check can't see reflection, configuration values and flags, database data, or calls between services (D620).
- Jira's status moves follow a mapping the team writes; a workflow that can't reach the status is listed, not forced (D624).
- Phase 6's review and Phase 7's CI recipe stay GitHub-only (D613); on GitLab a release MR gets the release check but no CI job.
- Phase 3 is `needs review` (its contracts are behind Phase 1a's); 7b uses only its Jira adapter and posting under a login.

## End-of-phase report

Written 2026-12-10. **Closed on the owner's word (D651: "lets just say its good")** after bar 6's second read, partly done. Bars
1–5b met (bar 4 live but for one part owed, below; bar 3's owed tracker post met on YouTrack after closing, D652); bar 6 accepted by the owner, not met as frozen. Live runs on the
public fork `hohkokyoung/Sonarr` and a gitlab.com copy; nothing pushed to a client's repo.

### 1. What was built

**Layer 1, the plan (D631, D632).** `stangent release plan <KEY>... --source dev --to uat`: each ticket's commits (keys in
messages and trailers, merge commits' branch names, MR titles through the code host), what the target lacks by change (patch
ids), the dependency check on the code map (a left-out ticket's code a released one needs, "added" or "changed", 🟡 when
guessed), migrations in order, changes on the target the source lacks, the unplaced listed. Reads only.

**Layer 2, the branch (D633).** `release build | continue | drop`: the branch cut from the target in a worktree of its own,
cherry-picks with `-x`; a conflict stops with a summary by code and four choices; the full suite; the release check; the
record. Separate prod branches copy the tested uat branch and name each difference. Nothing pushed.

**Layer 3, GitHub, the deploy and the tracker (D637).** `release open` (push, one MR per release found by a hidden key, the
record to the standing `stangent/releases` MR), `release status` (merged, by whom, the deploy's checks on the merge commit;
`main.yml`'s `release-status` job), `release jira` (the list after a passed deploy, `--post` posts exactly it), `release
back-merge`; the shared promotion.

**Layer 4, GitLab (D643).** The same `code-host` contract through the person's own `glab` sign-in, self-managed included.

**Layer 5, the AI steps (D645–D647).** `release advise | explain | rewrite | ai-check | show`, `release build --rewrite`,
`release continue --rewrite`, `plugin/scripts/release-run.sh`, `/stangent:release`; agents `stangent-release-adviser` and
`stangent-release-adapter`; one cap and ledger per release; every kept sentence and recommendation checked by code.

**Layer 6, the owner's read (D650, D651).** The release check laid out for the reader: a summary of what goes and what
stays, what to do next, held back after what each ticket changes with the AI's pick marked taken or not, the target-only
changes as an optional item that this release doesn't move, what found nothing folded; Phase 6's review hands over its headline
(`ReleaseBuild.BranchReview`); a record's Markdown shows the step its release is at now.

**Contracts.** Provides `release-record` 1 (widened twice, optional fields only: D637 (9), D647 (6); no reader yet) and
`code-host` 1. Consumes as declared above; `ci-recipe` stays 1 (the `release-status` job is additive).

### 2. Benchmark results

| Bar | Result |
|---|---|
| 1 (D631) | met on the scripted repo: every ticket's commits right, the one already on uat skipped and named, the doubtful three listed, both planted findings flagged |
| 1b (D632) | Sonarr, 10 real pairs: 3 of 3 that wouldn't build flagged, 0 false flags of 10 ([report](../benchmark/results/2026-12-05-release-1b/README.md)) |
| 2 (D633) | met on the scripted repo: the planted conflict stops, each of the four choices carries on, `-x` lines, the suite in the check, the record valid, the prod branch names its planted difference |
| 3 (D640, D652) | live on the Sonarr fork: (a)–(f) and (h) met; (g) refused a failed deploy live (D640), and its post met live on YouTrack 2026-12-10 (D652): an unreachable status listed, comments and moves only after a passed deploy, nothing posted twice ([results](../benchmark/results/2026-12-09-release-bar3/README.md), [post](../benchmark/results/2026-12-10-release-tracker/README.md)) |
| 4 (D644) | live on a gitlab.com copy: (a), (b), (c), (f) met; (e) read the merge, a real pipeline's result owed ([results](../benchmark/results/2026-12-09-release-bar4/README.md)) |
| 5 (D648) | met live: 3 before → after sentences, 2 "what each side does", 2 recommendations, each re-checked by code; $0.08 (bar: under $2) ([results](../benchmark/results/2026-12-10-release-bar5/README.md)) |
| 5b (D649) | met live: 10 of 10 rewrites pass code's four checks on real Sonarr pairs, $1.10 (bar: 7 of 10, under $5); two pass without really being the ticket ([results](../benchmark/results/2026-12-10-release-5b/README.md)) |
| 6 (D650, D651) | first read missed (noise; three misreads and a check question on the mock); after the new layout, item 1 read right, the rest not read: accepted by the owner, not met as frozen ([pack](../benchmark/results/2026-12-10-release-bar6/reading.md), [notes](../benchmark/results/2026-12-10-release-bar6/read-notes.md)) |

Paid AI steps in all: $1.26 (bar 5 $0.16 with its first run, bar 5b $1.10). Bar 6's two fresh checks (the mock, the code) ran
as agents in the session, about 67K and 98K tokens. Not measured on the other D6 repos: releases need a team's branches, and only Sonarr's fork has them.

### 3. Decisions made or changed

D611–D630 (grilled, bars frozen), D631–D633 (layers 1–2), D637–D641 (layer 3, the live run, Jira skipped, the revert left),
D642 (YouTrack beside Jira), D643–D644 (layer 4), D645–D649 (layer 5 and its live runs), D650–D651 (layer 6), D652 (the
tracker post live, after closing). See
[`decisions.md`](../decisions.md).

### 4. Known gaps

- **Owed before a team relies on it:** a real GitLab pipeline's passing and failing result (D644). The live tracker post (D639)
  was met on YouTrack on 2026-12-10 (D652); Jira's own status move (`transitionJiraIssue`) still hasn't met Atlassian's real
  MCP, and a move YouTrack's workflow refuses wasn't tried live.
- **Bar 6 accepted, not shown:** nobody read all five items without asking; the promotion layout was never read by a person.
- A rewrite is checked for running, not for being the ticket: bar 5b saw two that weren't. The adapter may now say "not
  possible without the other ticket" and nothing is offered (RL.3, D657), but a stub it doesn't own up to is still for the
  person reading it.
- A record is only as fresh as the last `release status` run for it; it now says when that was (RL.4, D656). The cut error
  after a passed rewrite was bar 5b's harness, not Stangent (RL.5, D655).
- The rest as grilled (above): no deploy or smoke tests, no unattended release, commits naming no ticket are invisible, the
  dependency check's blind spots, tracker status moves follow the team's mapping, Phase 6's review and CI recipe GitHub-only.

### 5. Impact on other phases

No contract changed version. Phase 6's `PrReview.StaleWarning` is public with a `releaseBranch` wording (no change for a PR);
`pr-review` stays 1. Phase 8 (the dashboard) is the first reader of `release-record` 1.

### 6. Follow-ups

The owed live check (D644; D639's met by D652); `improvements.md` RL.1–RL.2 (YT.3 and YT.1, a tracker-neutral `release tickets`, built after closing, D653, D654; RL.3–RL.5 built after closing, D655–D657);
the guardrail and audit gaps of §13–14 that touch releases (pushes, posting, records kept on one machine).

