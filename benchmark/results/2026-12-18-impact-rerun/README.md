# Impact rerun on today's graph (2026-12-18)

The owner asked whether the ~50% change-impact recall was old. D28's history tests (Test 1, Test 2 / Gate 1) rerun with
today's graph at the commits pinned in `benchmark/repos.tsv`, the same as `2026-10-19-phase1c-*-history.json`. Free: no AI.

## How it ran
- Fresh clones (`--filter=blob:limit=200k`) at the pinned commits, `stangent init`, `configs/<name>.yaml` and `.global.json`
  where they exist, `stangent graph build` (Stangent at `5c5a88a`; the graph code is unchanged by the uncommitted webhook work).
- `Stangent.Benchmark <clone> --skip-build-test [--sdk-override …]`; outputs here as `<repo>-history.json`, builds as `<repo>-build.json`.
- nopCommerce's first score counted 0 fixes: its clone's commit-graph cache named a commit the clone lacked (`git log` exit 128,
  "in the commit graph file but not in the object database"). The cache files were deleted and it was scored again.
- Sonarr's build had one load error, as in October's runs: `Sonarr.Windows.Test.csproj: restore failed: exit 139`.

## Result

| Repo | Run | Fixes | Graph ≤ 2: recall | + co-change top 10 | Median answer (files) | Test 1 cases | Test 1 lines | Test 1 lines+deps |
|---|---|---|---|---|---|---|---|---|
| Sonarr | Oct | 87 | 0.462 | 0.524 | 48 | 649 | 0.356 | 0.472 |
| Sonarr | Dec | 87 | 0.462 | 0.524 | 47 | 649 | 0.362 | 0.478 |
| bitwarden/server | Oct | 91 | 0.444 | 0.484 | 119 | 813 | 0.239 | 0.351 |
| bitwarden/server | Dec | 98 | 0.466 | 0.500 | 182 | 941 | 0.222 | 0.333 |
| nopCommerce | Oct | 44 | 0.451 | 0.462 | 109 | 691 | 0.338 | 0.420 |
| nopCommerce | Dec | 36 | 0.338 | 0.382 | 130 | 728 | 0.361 | 0.438 |
| Kavita | Oct | 23 | 0.030 | 0.119 | 36 | 93 | 0.127 | 0.174 |
| Kavita | Dec | 23 | 0.030 | 0.119 | 36 | 93 | 0.242 | 0.289 |

Test 1 is "from one file of a commit, its other files", certain links only; Gate 1 is Test 2's "what broke".

## How to read it
- **Sonarr and Kavita are like for like** (the same fixes and cases): "what broke" is unchanged (46%, 3%). Kavita's "the rest of a
  commit" nearly doubled (13% → 24%), Sonarr's moved by under a point.
- **bitwarden and nopCommerce aren't:** the history read gave a different set of fixes (98 against 91, 36 against 44), so their
  changes mix the graph with the case set. bitwarden's answers grew wider (median 119 → 182 files) for +2 points; nopCommerce's
  "what broke" fell 11 points on 8 fewer fixes while its Test 1 rose 2. Why the sets differ is not traced: the clones differ from
  October's (rename detection hit `diff.renameLimit` on nopCommerce).
- **No fundamental change:** the graph rebuild since October added facts for flows (labels, effects, screens), not the kinds of
  link Gate 1 misses (D65's blind spots: project and package files, test data, meaning-only edits).
