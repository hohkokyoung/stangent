# Bar 4's cases with the map only (no coverage), 2026-12-03

Asked in Phase 7's grill: can a PR's tests be picked from the code map alone, so CI keeps nothing between runs (D582)?
Free, no AI, no test re-run: bar 4's counted cases (D520, D521) picked again by `benchmark/tests-pick/maponly.py`
with each clone's `.stangent/coverage.json` moved aside; the broken tests are the ones bar 4's runs found.

| App | Cases | Broken tests picked | Mean share of the suite | With coverage (D521) |
|---|---|---|---|---|
| Sonarr | 11 | 32 of 32 | 35.8% | 32 of 32, 8.2% |
| Kavita (forward) | 1 | 1 of 1 | 32.9% (level 1) | 1 of 1, full suite (level 3) |
| Kavita (undo) | 1 | 1 of 1 | full suite (level 3) | 1 of 1, full suite |

Bar 4's words (≥ 95% picked, mean share ≤ 50%) are met on Sonarr. Without coverage the "hub by share" rule (run by 20%+ of
the test classes) can't fire, which is why Kavita's first case drops from the full suite to level 1. The graph's test cases
are counted by whole class, as a CI run of the pick would run them. Same 13 cases as bar 4, so the same small sample.

## Phase 7 bar 1 (b): again on layer 1's build (D586)

The same replay on the build that reads a change from the merge base (`tests pick --base`, D586), coverage moved aside:
Sonarr 32 of 32 at 35.8%, Kavita forward 1 of 1 at 32.9%, Kavita undo 1 of 1 (full suite). Unchanged: each case is picked
with `--base` its own parent, so the merge base is the base. Files `layer1-*.json`.
