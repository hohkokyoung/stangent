# Releases (Phase 7b)

The plan and its bars are in `phases/7b-releases.md`; the decisions are D611–D633.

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
lists them. Keys are read only for the release's Jira projects and `tickets.projects`. A ticket's commits are picked in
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
`release.prod` (default `main`); `separate` cuts `release/<target>-<date>` from the target. `--branches` and `--branch`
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

**The release check** (the MR's description, Markdown): the suite's result first; for a promotion, "same changes as tested"
or each difference; tickets in and left out with why; each conflict, what it clashed with and the choice; the dependency
findings and their choices; migrations; config files changed and lines that look like access rules (🟡); changes on the
target the source lacks (D621); services; the blind spots; then Phase 6's review.

**The record (D612, D633 (8), contract `release-record` v1).** `specs/releases/<target>/<date>-local.json` and its `.md`,
written in the checkout and left uncommitted; `local` becomes the MR's number with layer 3. Target, source, branch (base and
head), the MR (its description the check), tickets in and out with why, the branch's commits with the commit each came from,
the conflicts with their choices, the findings' choices, services (D622: `release.services`, else found by code, 🟡), tests,
migrations, dates, the deploy (`unknown` until layer 3), and for a promotion the tested branch, its record and each
difference.

**Promotion (D617 (3), D633 (10)).** Separate branches only: the tested branch's record must match its head; its commits are
copied with `-x`; `--hold` leaves tickets out. Each is compared with its copy, by patch id, then by the lines it adds; each
file that differs is named with both sides. With shared branches prod takes the same branch: nothing to build (layer 3 opens
its MR).

### Bars

- **Bar 1:** `tests/Stangent.Core.Tests/ReleasePlanTests.cs`, a scripted `main`/`uat`/`dev` repo with a real code map.
- **Bar 1b:** `benchmark/releases/` (D632): real Sonarr commit pairs, the truth by building.
- **Bar 2:** `tests/Stangent.Core.Tests/ReleaseBuildTests.cs`, a scripted repo with a pushed remote: four conflicts, one per
  choice and each kind, then a separate prod branch where a conflict is settled differently on purpose and named.
