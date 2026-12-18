# Releases (Phase 7b)

The plan and its bars are in `phases/7b-releases.md`; the decisions are D611–D647.

## Layer 1: `stangent release plan` (D615, D620, D621, D627, D631)

```bash
stangent release plan PROJ-12 PROJ-13 --source dev --to uat               # JSON
stangent release plan PROJ-12 PROJ-13 --source dev --to uat --format md   # the plan in plain words
```

Reads only: nothing in the repo changes. The code map is `pr review`'s, the checkout of the source's tip outside the repo
(D565; `STANGENT_MAP_DIR`, else `~/.stangent/maps/`), built or moved there first.

**Each ticket's commits (D615, D631 (1)–(3)).** Every non-merge commit on the source that the target lacks
(`git rev-list --cherry-mark target...source`), with the keys it names: in its message or a trailer; from a merge that
brought it, by the merged branch's name (`Merge branch 'feature/PROJ-16-tags'`, `Merge pull request #7 from
acme/feature/PROJ-14-page`) or the lines under the merge's subject; from an MR's title or branch once layer 3's code host
lists them (D637 (8): MRs merged into the source since the oldest commit the target lacks, when `origin` is on GitHub; the
plan's `mergeRequests` says how many were read, or why none). Keys are read only for the release's Jira projects and `tickets.projects`. A ticket's commits are picked in
the source's order (`picked`); merges never are.

- A commit whose change is already on the target under another id (patch ids) is `skipped`, with the target's commit in
  `onTargetAs`.
- `status` per ticket: `ready`, `partShipped` (some of its commits on the target, by patch id or found in the target's
  history, `onTargetIn`; some not), `onTarget` (all there), `notFound`.
- A back-merge (the source merged into a feature branch, or a merge naming a key only on the side merged into) names
  nothing, whatever its body says.

**Listed, never guessed (D111, `unplaced`):** `keysNotFound`; `otherTickets`, a picked commit that also names a ticket
outside the release; `partShipped`; `noTicket`, every commit the target lacks that names no ticket (no release takes it
unless a person adds it); `mergesWithOwnChanges`, a merge holding a conflict fix of its own (merges are never picked).
`shared` lists every commit naming two tickets; `leftOut` the other tickets on the source the
target lacks.

**The dependency check (D620 (1), D627, D631 (4)–(5)), `dependencies`.** Each line of a file a released or left-out commit
touched is owned by the commit that last changed it at the source's tip (`git blame -w`). A finding: a line on the map
from a point holding the released ticket's lines to a point a left-out commit changed, when the ticket's own added lines
name it. ✅ when the compiler proved the line; 🟡 when a detector guessed it or it runs through an interface. `kind`:
`added` when the point's declaration isn't on the target as it is at the source (the release won't build without it),
`changed` when it is (the release runs on the target's older version). Each finding offers three `choices`: add the
left-out ticket (or commit), hold the released one back, or release it without and say why. `notMapped` lists a ticket's
code files with no point on the map; `blindSpots` names what the map can't see, every time.

**Migrations (D620 (2)), `migrations`.** A file added under a folder named `migration(s)`, `migrate` or `db_migrations`
whose name starts with its number. `missing`: every one on the source the target lacks, in number order, and whether it
goes in this release, is left out, or names no ticket. `outOfOrder`: a released migration numbered after a left-out one.

**Changes on the target the source lacks (D621), `targetOnly`:** by change, so the target's cherry-picked copies of
source commits aren't listed. Layer 3 offers the back-merge.

**Ticket titles** come through Phase 3's adapter (Jira, or a replay with `tickets.replay`); with neither set, none is read
and the plan says so.

## Layer 2: `stangent release build`, `continue`, `drop` (D614, D616, D617, D619, D633)

```bash
stangent release build PROJ-12 PROJ-13 --source dev --to uat --format md      # the plan made now, then the branch
stangent release build --plan plan.json --to uat --hold PROJ-14="waits for PROJ-15"   # a saved plan, a finding answered
stangent release continue --take ticket        # or --take target; or fix the files by hand, then continue alone
stangent release drop PROJ-13                  # the ticket's commits off the branch, the build carries on
stangent release build --promote release/uat-2026-12-07 --to main             # separate branches: prod copies uat's commits
```

Nothing is pushed and the person's checkout isn't touched: the branch is built in its own worktree,
`.stangent/releases/<branch>/worktree` (git-ignored), and a conflict is fixed there.

**The branch (D617, D633 (2)).** `release.branches` in `stangent.yaml`: `shared` (the default) cuts `release/<date>` from
`release.prod` (default `main`; the environments before it, each with its branch, are `release.environments`, default `{dev: dev, uat: uat}`, D816, which names no prod); `separate` cuts `release/<target>-<date>` from the target. `--branches` and `--branch`
change one build. A branch that exists is refused.

**Before anything is made (D627).** Every dependency finding of the plan needs a choice: add the left-out ticket to the keys,
`--hold KEY=why`, or `--without KEY=why`. A finding left open stops with `decision_needed` and the findings listed. A saved
plan whose source or target has moved is refused (`plan_stale`).

**The picks (D616).** `git cherry-pick -x`, one commit at a time, in the source's order. A pick a choice leaves empty stays as
an empty commit, so every pick is on the branch with its `-x` line.

**A conflict stops (D614, D633 (4)–(6)).** Exit 0, `state: stopped`, and the summary (`--format md` prints it): the ticket and
commit; each clash's file and lines on the branch and in the commit; the commit that last changed the branch's lines
(`git blame -w`) and its ticket; and what it clashed with: `release` (an earlier commit of this release), `leftOut` (the
commit's own lines were last changed by a commit the release doesn't take, named with its ticket), or `target`. The choices:

| Choice | Command | What happens |
|---|---|---|
| the ticket's version | `release continue --take ticket` | each clash takes the commit's side; the rest of the file as git merged it |
| the target's version | `release continue --take target` | each clash keeps the branch's side |
| drop the ticket | `release drop <KEY>` | its commits come off (later picks applied again, their fixes kept); the tickets after it that change the same files are named |
| by hand | fix the files, then `release continue` | refused while a conflict marker is left |

Taking a side isn't offered when a file was deleted on one side. The build's state is `.stangent/releases/<branch>/state.json`,
its lifecycle `release-build` (building, stopped, built) on the state module.

**When every commit is in (D619, D633 (7)).** The full suite as `ci tests --full` runs it (the branch's `ci.testCommand`), in
the worktree; Phase 6's free review of the branch against the target; then the release check and the record. A failing suite
leads the check and stops nothing.

**The release check** (the MR's description, Markdown), laid out for the person reading it (D650, bar 6). The head: a title
naming the tickets; the suite's result; a summary as a labelled list (going out; not going, each with where it stays and why,
a needed ticket not asked for "stays there too"; conflicts; for a promotion, "same changes as tested" or how many differ); what
to do next (failing tests first; merge into the target; after the deploy `release status`, then `release tickets`; how to ship
what was held back later); and Phase 6's ⚠ line when its inputs were made on an older target, in a release's words. Then,
after a hidden marker (`ReleaseRecord.BodyMarker`): what each ticket changes (layer 5), rewrites, each conflict with "Decided
when the release was built" and the AI's pick as "AI recommended the same" or "AI's other suggestion (not taken)"; held back,
one heading per ticket (why, the decision, the AI's pick, the same way); dependencies released despite a finding; migrations;
config and access, and services, only when they found something; "Optional, not part of this release: uat → dev" for changes
on the target the source lacks (D621), saying the release doesn't move them. Folded at the end (`<details>`): Phase 6's review
when it found nothing (open when it found something or couldn't run), the checks that found nothing, the blind spots, how the
release was built. No decision ids. A shared promotion writes prod's own head over the tested check's details.

**The record (D612, D633 (8), contract `release-record` v1).** `specs/releases/<target>/<date>-local.json` and its `.md`,
written in the checkout and left uncommitted; `local` becomes the MR's number with layer 3. Target, source, branch (base and
head), the MR (its description the check), tickets in and out with why, the branch's commits with the commit each came from,
the conflicts with their choices, the findings' choices, services (D622: `release.services`, else found by code, 🟡), tests,
migrations, dates, the deploy (`unknown` until layer 3), and for a promotion the tested branch, its record and each
difference. The `.md` is the facts as a table, then the check with its next steps as the release stands now (D650): merged
and the deploy failed, "find out why"; passed, the tracker; told, nothing left; never "merge" again.

**Promotion (D617 (3), D633 (10)).** Separate branches only: the tested branch's record must match its head; its commits are
copied with `-x`; `--hold` leaves tickets out. Each is compared with its copy, by patch id, then by the lines it adds; each
file that differs is named with both sides. With shared branches prod takes the same branch: nothing to build (layer 3 opens
its MR).

## Layer 3: GitHub, the records MR, the deploy's result, Jira (D613, D621, D623–D625, D637)

```bash
stangent release open                                   # push the built branch, open (or edit) its one MR, the record to stangent/releases
stangent release open --branch release/2026-12-07 --to main   # shared branches: the same tested branch, its MR into prod
stangent release status --push                          # each opened release: merged? by whom? the checks on the merge commit
stangent release tickets --branch release/2026-12-07    # after a passed deploy: the list for the tracker, shown and saved
stangent release tickets --branch release/2026-12-07 --post   # posts exactly that list under your own login
stangent release back-merge --from uat --into dev       # the target's own changes back into dev, as a release of its own
```

**The code host (contract `code-host` v1, D613, D637 (1)).** `ICodeHost` in `src/Stangent.Tickets/Release/CodeHost.cs`, GitHub
through the person's own `gh` sign-in (`GITHUB_TOKEN` in CI), GitLab through `glab` (layer 4, below): the default branch; find an MR by head, base and a hidden key
(`<!-- stangent-release: <head> -> <base> -->`); open, edit, read it; its commits; the MRs merged into a branch; the checks on a
commit. Pushing is git's, for every host: only `release/…` and `stangent/releases`, each with `--force-with-lease` naming where
Stangent last left it, so someone else's push is never overwritten (`push_refused`).

**`release open` (D637 (2), (3)).** The build must be `built`. The branch is pushed; its MR into the target opened, or the open one
edited (a closed one reopened; a merged one refused): never two. Title and description from the record (the release check). The
record takes the MR's number, `specs/releases/<target>/<date>-<MR>.json`, keeps when the MR first opened, and goes to the records
MR; the uncommitted `-local` copy in the checkout is then removed. Every refusal comes before the push: a merged MR, and on a
shared branch another target's MR open or merged on it. A closed MR is reopened before the push, else a new one opens. With shared branches `--to` prod (`release.prod`) is the promotion: refused
unless uat's MR is merged and the branch is still at the head uat's record tested; its record is kind `promotion`, pointing to uat's, "same branch as
tested". With separate branches prod's own branch comes from `release build --promote` (layer 2) and is opened like any release.
The result lists the target's own changes the source lacks and the back-merge command.

**The records MR (D625, D637 (4)).** `stangent/releases`, cut from the default branch, only ever adds files under
`specs/releases/`. Each change is one commit made through a scratch index (the checkout isn't touched): on top of the branch,
unless everything on it is already in the default branch (its MR merged), then on the default branch's tip (pushed with the
lease). A closed records MR or one that failed to open loses nothing; the next change opens a new one. One MR into the default branch, its description
each record with its MR, merge, when its status was last read ("status read 2026-12-08 14:02 UTC", or "status not read
yet", D656) and deploy. A person merges it. `release build --promote` finds a tested record there too.

**`release status` (D623, D637 (5)).** Records are read from `stangent/releases` (else the default branch). Each with an MR that is
open, or merged with its deploy not yet `passed` or `failed` (`--branch` reads one again even then): the MR's state, who merged it
and when, its merge commit; then the checks on that commit, check runs and commit statuses: `release.deployChecks` names them (one not
started yet counts as running: name them, so a deploy job not yet queued is never read as passed), else every one but
Stangent's own `main.yml` jobs (`release-status`, `stangent`, `suite`). Any failed `failed`; any queued or running `running`; all done `passed`;
none `unknown`; each check kept in `deploy.checks`. `--wait M` reads again every 30 s while one is running. Every good read is kept as `dates.statusRead` and the
record is written even when nothing else changed (D656, RL.4), so a record nobody has read for days can be told from one read
an hour ago; its Markdown table and the records MR show it as a date, never "2 days ago" (the text is committed and an age
would be wrong the day after); a read the host refused keeps the last good one. A read time alone goes only onto a records MR already open, never
opens one: merging the records MR is a push to the default branch, which runs `release status --push` again, so it would open the
next one forever (fresh check). So while the records MR is open, each `--push` run with a record to read is one commit on it; once
it is merged, the committed read time stays until something new is read (a merge, a deploy result). `--push` writes the
records; without it nothing leaves the machine. A release whose checks can't be read is named, the others go on. Phase 7's
`main.yml` runs it after each push (docs/ci.md).

**The ticket tracker (D624, D637 (6), D654).** `release tickets` (its old name `release jira` still works) tells whichever
tracker `adapters.tickets` names, Jira or YouTrack, and its messages name that tracker. `release.tickets.status` maps each target
to the team's status (`uat: In UAT`, `main: Done`); the old `release.jira.status` is still read, and where both name a target
`release.tickets` wins. The record's key stays `jira`. `release tickets` refuses unless the record's deploy is `passed`. The list: each released ticket's comment (target, MR, branch, who
merged it and when, the deploy and its link) and its move from its current status to the mapped one, read through the tracker
(on Jira, the ticket, then `getTransitionsForJiraIssue`; on YouTrack, the State field's values, D642 (6)): already there, one transition reaching it, or unreachable (listed with what the
workflow offers, never forced); each held-back ticket's comment naming why, no move; a target with no mapping, comments only. It
is saved under `.stangent/releases/jira/` with its hash; `--post` notes each post there as it is made, so a run that
fails before the record is written posts only what's left when run again. `--post` reads the list again, refuses if it differs (`list_changed`) or
was never shown (`not_shown`), posts each comment and move under the person's login (`transitionJiraIssue`, directly or through
the MCP's `executeWrite`), one ticket's failure naming it and the others going on, then writes `jira` (who, when, each comment id
and move) into the record: a second post is refused (`already_posted`). Shown again after that, `release tickets` lists what was
posted from the record (who, when, each comment and move, each failure), reads nothing from the tracker and saves nothing (D653).

**The back-merge (D621, D637 (7)).** `release back-merge --from uat --into dev`: the commits on uat that dev lacks by change (merges
never), on `release/back-merge-uat-<date>` cut from dev, with `-x`; keys from their messages, a commit naming none added by id;
a squash-merged release MR (its subject a title Stangent writes) left out; then exactly `release build` (a conflict stops, `continue` and `drop` work; the suite; the check headed "Back-merge"; a record of
kind `backMerge` under `specs/releases/dev/`). `release open` then opens its MR into dev. A revert as a release of its own isn't
built yet.

### Bars

- **Bar 1:** `tests/Stangent.Core.Tests/ReleasePlanTests.cs`, a scripted `main`/`uat`/`dev` repo with a real code map.
- **Bar 1b:** `benchmark/releases/` (D632): real Sonarr commit pairs, the truth by building.
- **Bar 2:** `tests/Stangent.Core.Tests/ReleaseBuildTests.cs`, a scripted repo with a pushed remote: four conflicts, one per
  choice and each kind, then a separate prod branch where a conflict is settled differently on purpose and named.
- **Bar 3:** `tests/Stangent.Core.Tests/ReleaseHostTests.cs`, (a)–(h) against a GitHub answering from memory, a bare remote and
  Atlassian's MCP faked; then the live run on the public Sonarr fork (asked first), (a)–(f) and (h) (D640); (g)'s post live on
  YouTrack (D652): `benchmark/results/2026-12-10-release-tracker/`. The tracker is whichever `adapters.tickets` names: on YouTrack
  the moves offered are the State field's values (D642 (6)), so "unreachable" means a mapped status the field doesn't have.

## Layer 4: GitLab (D613, D643)

Every layer 3 command works the same on GitLab: `release open | status | jira | back-merge`, the records MR, and the merged MR
titles `release plan` reads. Nothing above the contract knows which host it is on.

```bash
glab auth login --hostname gitlab.com      # once: Stangent goes through your own glab sign-in, as through gh on GitHub
stangent release open                      # the same commands; the MR is a GitLab merge request (!12)
```

**Which host (D643 (2)).** `adapters.codeHost` in `stangent.yaml` (`github` or `gitlab`) when set; else the `origin` remote:
github.com is GitHub; gitlab.com, or a server whose name has "gitlab" in it, is GitLab, and that server is the one glab is told
to use. A team's own GitLab under another name writes `adapters: { codeHost: gitlab }`. Anything else is refused,
`unknown_code_host`. A sign-in written into the remote's address is never kept or shown. A GitLab under a subfolder
(`example.com/gitlab/`) isn't handled.

**Signing in (D643 (1)).** `GitLabHost` (`src/Stangent.Tickets/Release/GitLabHost.cs`) calls GitLab's REST API through
`glab api --hostname <server>`; in CI glab reads `GITLAB_TOKEN`. Stangent never holds a token. No glab: `glab_missing`; not
signed in: `glab_auth`; a passing fault is tried once more (a write only when GitLab said it was busy). A closed MR GitLab
won't reopen (its branch gone) gets a new MR.

**MRs (D643 (4)).** The number is the MR's project number (`iid`). Opened or locked is open. A release MR is opened with
"delete source branch" off, since a shared branch is promoted from it later; if someone deletes it when merging anyway, the
promotion pushes it back at exactly the head uat tested (D643 (6), on GitHub too). The commit the merge left on the target is
the merge commit, else the squashed commit, else (a fast-forward) the MR's head; who merged it is `merge_user`.

**The deploy's result (D643 (3)).** The merge commit's commit statuses run for the branch the MR merged into (never the release
branch's own jobs, which a fast-forward merge's commit also carries), every page, the latest of each: every pipeline job, and
any status another tool posted. `success` and `skipped` pass; `failed` and `canceled` fail, except a failed job allowed to fail
that `release.deployChecks` doesn't name; a named job that was skipped fails (on GitHub too: it didn't run); `manual` (waiting for a person to start it) is left out unless named, then waited for;
anything else (created, pending, running, scheduled, …) is still running. Then as on GitHub: named checks only, a named one not
there yet waited for, else every one but `release-status`. Name the deploy job in `release.deployChecks`.

**What GitLab doesn't get.** Phase 6's review and Phase 7's CI recipe stay GitHub-only (D613): on GitLab a release MR gets the
release check but no CI job, and `release status` is run by a person (there is no `main.yml` job to run it after a merge).

### Bar 4

- `tests/Stangent.Core.Tests/ReleaseHostTests.GitLab.cs`: bar 3's (a), (b), (c), (e) and (f) against a GitLab answering from
  memory and the same bare remote; how job statuses read; the merge, squash and fast-forward commits; picking the host from
  `origin`; a deleted release branch put back for the promotion.
- The live run on a gitlab.com copy, `benchmark/results/2026-12-09-release-bar4/` (D644): (a), (b), (c), (f) met; (e)'s real pipeline
  results owed, since gitlab.com runs none until the account is verified.

## Layer 5: the AI steps and `/stangent:release`, under a cap (D628, D629, D614 (4), D561, D645–D647)

```bash
stangent release plan PROJ-12 PROJ-14 --source dev --to uat > plan.json
plugin/scripts/release-run.sh advise --plan plan.json --max-cost 1        # advice on the plan's dependency findings
stangent release build --plan plan.json --to uat --max-cost 1 --rewrite PROJ-14="the refactor waits" --format md
plugin/scripts/release-run.sh rewrite                                     # the stopped ticket rewritten onto uat; code checks it
stangent release show --format md                                         # the stop, the advice, the rewrite's checks
stangent release continue --rewrite                                       # accept it (or: stangent release drop PROJ-14)
plugin/scripts/release-run.sh advise                                      # at a conflict: what each side does, a recommendation
plugin/scripts/release-run.sh explain                                     # once built: each ticket before → after
```

`/stangent:release <KEY>... to <target> [cap <usd|none>]` (`plugin/commands/release.md`) walks a person through all of it in
their Claude Code session: it asks the cap first, shows each recommendation beside its choices, and asks the person at every
choice. It never picks, never runs git, never merges and never posts without the person's yes.

**Three parts, as every AI step (D60, D647 (1)).** `stangent release advise | explain | rewrite` prepares the step and hands it
out (`next`); `plugin/scripts/release-run.sh` runs the agent headless with the model and effort `stangent.yaml` pins; `stangent
release ai-check --usage <result>` checks the answer by code, keeps what passed, and hands out the next step. The person's own
Claude session never writes a recommendation: its cost can't be capped or checked.

**One cap per release (D126, D647 (2)).** `--max-cost` (on any of the commands, or `release build`), else `release.maxCost` in
`stangent.yaml`; `none` means no total. The release's ledger is `.stangent/releases/ai/<id>/` (the id from the source's and
target's commits and the tickets), so the plan's advice, a conflict's advice, a rewrite and the words share one cap; the driver's
hard stop is what's left of it. Each call at most $0.15 (advice), $0.30 (the words, a ticket), $1 (the rewrite), with one retry
while money is left. A call the driver stopped after still goes on the ledger (`ai-check --record-only`). No cap chosen: no AI
step, no rewrite offered, and the release check says "No AI ran: no cost limit set".

**Advice at a choice (D629, D614 (4)), `stangent-release-adviser`, read-only** in a throwaway worktree. One call for all of a
plan's findings (items `finding-1`, …; the choices are D627's three, and with a cap `rewrite` for an "added" finding), one per
conflict (item `conflict`; the conflict's choices, `rewrite` the fifth under a cap). The input gives the commits involved with
their lines numbered: the finding's ticket's and the left-out ones it needs; the conflict's commit and the commits its clashes
name. **Code keeps a recommendation only when** it names an item given, once, and one of that item's offered choices, and cites
at least one line those commits add or remove (a cite that isn't one is trimmed); else it is dropped and the choices show bare.
At a conflict it also says what each side does, each side kept only with such a cite. The build keeps the plan's kept advice
beside each finding's choice (`decisions[].recommendation`) and a conflict's beside its choice (`conflicts[].recommendation`,
`sides`); the release check shows it beside the decision as "AI recommended the same" or "AI's other suggestion (not taken)"
(D650), and a conflict's summary as "AI recommended: …, because … (cites). You decide."

**The words (D561's step).** Once built, `stangent-change-explainer` per ticket on its commits on the branch, checked exactly as a
PR's (every change and risk cites a line the ticket adds or removes). When every ticket is done, or the cap runs out, the record
is written again (`ai.words`) and the release check gets "What each ticket changes (by AI, every sentence tied to a changed
line)"; a ticket the cap left out is named.

**The rewrite (D628, D646, D647 (5)), `stangent-release-adapter`.** Offered at a conflict (the fifth choice) and before a ticket
`release build --rewrite KEY=why` named (a finding's ticket, instead of `--without`; refused with no cap). The build stops; the
rewrite runs in a scratch worktree of the release branch as it stands (`.stangent/releases/<branch>/rewrite`), covering the
ticket's commits from the stop on. The agent edits files only: no git, no shell. Then code checks four things:

1. **files:** only the ticket's files (every path its commits touch) or a path a commit the release leaves out moved one of them
   from (renames followed back). A change outside them, or none at all, fails.
2. **builds** and 3. **suite:** the full suite in the scratch copy, one run (D646): every test must pass, an old failure too.
4. **ownTests:** the test classes in the ticket's changed C# test files, run by name, at least one test and none failing; a
   ticket that changes no test says so; other stacks' tests stand on the suite.

The tree checked is written right after the files check; the accept takes exactly that tree, so nothing a build or a test run
left in the folder reaches the branch. A test file the ticket adds that the rewrite leaves out fails check 4; on a repo whose
tests run on Microsoft.Testing.Platform, check 4 stands on the suite. The ticket's later commits that it shares with another
ticket aren't folded into the rewrite: they are picked as they are. A failing check gets the retry with what failed (the folder
put back to the adapter's own edits); failing again, the rewrite is shown failed, isn't made again at that stop, and `release
continue --rewrite` refuses it. A rewrite needing a new file of its own outside the ticket's fails check 1 (D628 (2)); the
adapter could weaken the ticket's own tests, which only the person reading the diff sees. A passed one is shown beside the original; `release continue --rewrite` takes it as one commit, its message saying
it was rewritten by AI and from which commits, the ticket's later picks dropped into it; the record (`ai.rewritten`,
`commits[].rewritten`) and the release check (⚠ "Rewritten by AI") say so. `release drop KEY` rejects it (the ticket held back,
its decision `rewrite: rejected`).

**"Not possible without the other ticket" (D657, RL.3).** Bar 5b saw two rewrites pass every check without being the ticket
(a stand-in class that always passes, a comment only), because what they change came with the left-out ticket. The adapter may
now answer `possible: false`, editing nothing, its `summary` saying what the ticket can't work without and which ticket brings
it. Code then builds and runs nothing, gives no retry (an answer, not a failure), throws away whatever the adapter left in the
scratch copy, and records the rewrite `notPossible`: never offered, `release continue --rewrite` refuses it
(`rewrite_not_possible`). The stop says to hold the ticket back (`release drop KEY`) or add the other one, planning the release again with every ticket
still in it plus the other (`release plan PROJ-14 PROJ-2 PROJ-15 --source S --to T`); the other one is the finding's ticket at a
rewrite stop, else the tickets of the left-out commits the clashes were written on, never the ticket itself or one already in. Dropped, its decision says `rewrite: notPossible` and the drop's reason is the adapter's words, so the
release check's "Held back" says why. Once any rewrite was made at a stop, the stop's choices no longer list making one. It
catches only a stub the adapter owns up to; one it doesn't is still for the person reading the diff.

**Found building it, fixed in layer 2:** a conflict on a file a left-out commit renamed (PROJ-15 moved `Greeter.txt` to
`Hello.txt`, PROJ-14 changed `Hello.txt`) read the commit's side under the branch's name, found nothing, and never named PROJ-15;
the summary now reads the commit's own name for the file (`ReleaseConflict.TheirPath`).

### Bar 5 and 5b

- `tests/Stangent.Core.Tests/ReleaseAiTests.cs` (a fake agent): a recommendation kept, one dropped for a choice not offered or a
  cite outside its commits; a conflict's sides and recommendation kept beside the person's different choice; the words per
  ticket with an uncited item dropped; one cap across the plan's advice and the words, no retry once spent; the rewrite passing
  its four checks and accepted, and one failing the files check and the suite, never offered; no cap, no AI.
- `tests/Stangent.Core.Tests/ReleaseRunDriverTests.cs`: the driver with a fake claude.
- Bar 5 live (D648): `benchmark/releases/bar5.sh`, `score_bar5.py`, results in `benchmark/results/2026-12-10-release-bar5/`.
- Bar 5b live (D649): `run_rewrites.py`, results in `benchmark/results/2026-12-10-release-5b/`: 10 of 10 pass, $1.10; two pass
  without really being the ticket, each saying so in its summary, which the person reads before accepting.
- The paid runs as frozen: bar 5b on 10 Sonarr pairs that break without the earlier commit (D645,
  under $5), each asked first.
