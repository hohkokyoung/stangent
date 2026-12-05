# Releases (Phase 7b)

The plan and its bars are in `phases/7b-releases.md`; the decisions are D611–D632.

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

### Bars

- **Bar 1:** `tests/Stangent.Core.Tests/ReleasePlanTests.cs`, a scripted `main`/`uat`/`dev` repo with a real code map.
- **Bar 1b:** `benchmark/releases/` (D632): real Sonarr commit pairs, the truth by building.
