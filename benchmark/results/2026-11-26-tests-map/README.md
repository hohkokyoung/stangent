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

## Bar 2 on Sonarr, 2026-11-26: the switch-off check — failed by one (D500)

Product `37284cb`; harness `6c8f60c` with planting fixes `c81468a`, `9c82214`, `69ae2ed` (each before a valid planted result).
Baseline (`tests check`, every exit a class runs): 96 pairs, 70 `checks`, 3 `runs-only`, 18 `cant-switch-off`, 5 `fails-today`.

| Part | Bar | Result |
|---|---|---|
| False: pairs whose asserts name the exit's error but come out `runs-only` | ≤ 5% | **2 of 63 (3.2%)**, passed |
| Planted weak tests caught (asserts commented out) | all | **29 of 30** counted (10 planted classes failed before any switch, not counted): failed |

The miss: `RssParser.cs:200` throws UnsupportedFeedException, which `RssParser.cs:72` catches per item; D498's wrap changes
the type, so the error escapes and an assert-free test fails anyway: the switch changed more than the exit. Files:
`bar2-sonarr.json`, `bar2-sonarr-checked-baseline.json`, `bar2-sonarr-planting-2.json` (the run before the last planting fix).

## Bar 2 again, on D500's fix attempt — failed, worse (D501)

Product `c599813`. Baseline 96 pairs: 47 `checks`, 5 `runs-only`, 39 `cant-switch-off`, 5 `fails-today`. False **4 of 46 (8.7%)**,
over the 5% bar; planted **30 of 31** caught, the same miss (`RssParser.cs:200`: switching its condition instead also lets the
feed item fail later, so an assert-free test still fails). File: `bar2-sonarr-d500-fix.json`.

## Rethink of bar 2 (D502): the miss was the harness's

Five free runs of single classes in a scratch worktree of the Sonarr clone (no product change):

| Run | Change | Result |
|---|---|---|
| A | planted `TorrentRssIndexerFixture` + `37284cb`'s wrap at `RssParser.cs:200` | 1 of 11 fails: `ExpectedErrors(1)` at the test's line 308, "1 Error(s) were expected but 2 were logged" |
| B | planted + `c599813`'s condition switch | the same test, the same assert (a FormatException logged instead) |
| C | `HDBitsParser.cs:36` wrapped, `HDBitsFixture` as is | `should_warn_on_wrong_passkey` fails on `ExpectedWarns(1)`: the wrap moved the error from a warning to an error log |
| D1 | planted, with `ExpectedErrors(1)` also neutralised (`IgnoreErrors(); IgnoreWarns();`), no switch | 11 of 11 pass |
| D2 | as D1, with the wrap | 11 of 11 pass: caught |

The planting's assert words missed Sonarr's log-count asserts (`ExceptionVerification.Expected*`), so the "weak" copy still
checked the exit; the product's `checks` was right. Sonarr's test base also fails any passing test that logged an unexpected
error or warning, which no planting of the class reaches. D501's 4 false rows each fall through to a sibling exit throwing
the same type, so `runs-only` is right for that exit; `assertNamesError` can't tell exits apart. D500's 2 are the app's
catch-all (`NzbValidationService.cs:62`) re-wrapping any error as the asserted type: a real limit of the switch.

## Bar 2 on the fixed planting (D503) — passed (D504)

Product and harness `b71eb95` (`37284cb`'s switch plus the warnings pragma; planting also ignores Sonarr's log checks, makes
strict mocks loose, scans verbatim strings). The saved `37284cb` baseline, seed 5, the same 40 pairs.

| Part | Bar | Result |
|---|---|---|
| False (unchanged baseline) | ≤ 5% | **2 of 63 (3.2%)** |
| Planted weak tests caught | all | **39 of 39** counted (1 fails before any switch: Mono `DiskProviderFixture`) |

Files: `bar2-sonarr-d503.json`, `bar2-sonarr-d503.log`.
