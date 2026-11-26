# Phase 5 bar 1, 2026-11-26: "tested by" from the graph against coverage (D493 (1)) — failed

Method: `benchmark/tests-map/README.md` (frozen before the run; harness fixes before any result: `6a55005`, `8720b47`).
Claims: `claims-<app>.json.gz` (from `--tested-by-claims`, product commit `8720b47`).

| App | Precision (claimed pairs whose exit line ran) | Recall (exits a test ran that list it) | Pass |
|---|---|---|---|
| Sonarr | **0 of 146** (4 tests didn't run; 13 runs had a failing test) | 4 of 4 (37 tests ran, 3 didn't) | **no** |
| Kavita | not finished: 5 of 171 runs; coverage made each test take ~250 s (3.8 s without), about 12 hours in all; stopped once Sonarr decided the bar | – | – |

**Why precision is 0:** the walk back from an exit crosses interface dispatch to every implementation, and Sonarr's tests mock
those dependencies (`Mocker`), so a test of one download client "reaches" every other client's proxy exit
(`HadoukenFixture.Test_should_return_validation_failure_for_old_hadouken` → `FreeboxDownloadProxy.cs:250`); and even a test that
truly calls the method seldom takes the exit's branch. Sonarr claims a median of 87 tests per reached exit.

Files: `bar1-sonarr.json` (every wrong and missed pair), `bar1-sonarr.log`, `bar1-kavita-partial.log`.

## Bar 1 again, on D495's fix (coverage per test class) — passed where measurable (D496)

Product `700c072` (map) / `539c98d`; harness `beb050c`, `7002c29`. `stangent tests coverage`: Sonarr 498 of 546 classes ran
(36 filtered out by its test filter, 12 all skipped on macOS), 22 min with 6 jobs; Kavita 128 of 129, 13.5 min with 3 jobs.

| App | Exits measured | Run by a class | Precision | Recall | Pass |
|---|---|---|---|---|---|
| Sonarr | 493 of 513 | 89 | **95 of 95** | 3 of 3 (37 tests ran 3 exits) | yes |
| Kavita | 480 of 521 | 8 | **9 of 9** | unmeasurable: 39 sampled tests ran no exit | precision yes, recall no data |

Kavita's 8: 20 exit lines are touched at all, 12 of them one-line guards where only the non-exit branch ran (not claimed).
Class grain makes this check nearly circular (README above); what it shows is that the map is stable and attributed to the
right class, not that tests cover much. Files: `bar1-class-<app>.json`, `claims-class-<app>.json.gz`, `coverage-<app>.json.gz`,
`coverage-<app>.log`.
