# Phase 5's tests map: the bars (D493)

## Bar 1: "tested by" against coverage (layer 1)

Frozen 2026-11-26, before any run. Free, no AI.

1. Claims, uncapped, from the product's own code:
   `dotnet run --project benchmark/Stangent.Benchmark -- --tested-by-claims <clone> --out claims.json`
   (each early-exit place once, with every test case the graph says reaches it).
2. `benchmark/tests-map/bar1.py <clone> claims.json <out> --pairs 150 --tests 40 --seed 5`
   - **Precision:** 150 sampled (exit, test) pairs; the test run alone with line coverage (`dotnet test --filter
     "FullyQualifiedName~<name>" --collect "XPlat Code Coverage"`); right when the exit's own line ran. (Fixed before any
     result, 2026-11-26: NUnit's adapter runs out of memory on an escaped `(` in the filter, so the filter is "contains"; a
     test whose name is a prefix of another's also runs it, which can only add lines.)
   - **Recall:** 40 sampled test cases, each run alone with coverage; every exit place whose line ran should list the test.
   - Left out before sampling: projects that can't run here (Windows, Mono, Integration, Automation). A test that doesn't
     run (passed + failed = 0: no match, skipped, ignored) is reported, not counted. A pair whose exit line has no coverage
     point in the run (a `throw` inside a longer expression) is reported as unmeasurable, not counted. A test that fails is
     counted (its lines up to the failure ran). (These three fixed before any result, 2026-11-26, after the fresh check.)
3. **Pass:** precision ≥ 0.95 and recall ≥ 0.80, on Sonarr (`~/Projects/stangent-bench/sonarr`, graph at `0bffefe`) and Kavita
   (`~/Projects/stangent-bench/kavita`, graph at `2d22536`).
4. **Fail:** D493 (1)'s one fix attempt: "tested by" from per-test coverage recorded by a full run, the graph only for code
   added since.

Results: `benchmark/results/<date>-tests-map/`.

## Bar 1 again, on D495's fix attempt (coverage per test class)

Frozen 2026-11-26, before the run. `stangent tests coverage` writes `.stangent/coverage.json` in the clone (its wall time
reported); claims as above, now test classes (`grain: test-class`, `measured` per exit). Then
`bar1.py <clone> claims.json <out> --grain class --pairs 150 --tests 40 --seed 5 [--extra-filter <tickets.testFilter>] [--build-args <the product's -p: properties>]`:
precision on (exit, class) pairs, the class re-run alone; recall on test cases run alone, each measured exit whose line ran
must list the test's class. Only exits marked measured count. Every run uses the coverage run's instrumentation settings
(migrations and test assemblies left out). Pass: precision ≥ 0.95 and recall ≥ 0.80 on Sonarr and Kavita.

After the fresh check of the fix (before any class-grain result): an exit on its own condition's line counts as run only
where every branch on it was taken; derived, generic and nested fixtures run under the runner's names; report paths match by
the shortest unique suffix; files are hashed before the run. **Known limit:** class grain makes this bar nearly circular
(the precision re-run uses the run that made the claim; recall compares a test with its own class's run), so it mostly
catches flakiness and wrong attribution; how many classes didn't run (`notRun` in `coverage.json`) is reported beside it.

## Bar 2: the switch-off check (layer 2, D493 (2), D497 (5))

Frozen 2026-11-26, before the run. Free, no AI. On Sonarr (its coverage map in place):
`benchmark/tests-map/bar2.py ~/Projects/stangent-bench/sonarr claims-class-sonarr.json <out> --stangent <stangent.dll> --max-planted 40 --seed 5`
1. `stangent tests check` on every exit a class runs: the baseline verdicts.
2. **False:** of the baseline pairs whose test file has an assert naming the exit's error, those `runs-only`; at most 5%.
3. **Planted weak tests:** for up to 40 seeded baseline `checks` pairs, every assert statement in the class's test files is
   commented out (an uncommitted change `tests check` copies into its scratch), `tests check --only <exit file>` runs, the
   file is put back. Caught when the pair is no longer `checks`; a planted copy that doesn't build or whose class can't run is
   reported and not counted. Every counted one must be caught.
4. **Pass:** false ≤ 5% and every counted planted test caught. Known limit: commenting out an assert can also remove the call
   it wraps (`Assert.Throws(() => call)`), so a planted test may stop running the exit at all; it still counts as caught,
   since the check must never call a test that checks nothing a checker.

Fixed before any planted result counted (2026-11-26, the first run's 40 planted copies all failed to build, so none was
counted): the weakened file starts with `#pragma warning disable` (Sonarr builds unused usings as errors, IDE0005), and the
assert pattern no longer matches a mock's `Setup(...).Throws(...)`. The baseline (`checked-baseline.json`) is kept.

Second fix before a valid planted result (2026-11-26): the rerun counted 19 of 40 (18 caught); the one "miss",
`DiskProviderFixture` on `DiskProviderBase.cs:271`, inherits all its tests from `DiskProviderFixtureBase` in another file
the planting never touched, so that copy still asserted (the harness's fault, not a miss); 20 copies still didn't build (an
assert continuing a statement begun on the line above was cut in half, CS1002). Now: a whole statement is commented out
from where it starts, and a fixture's base-class files are weakened too. The planted half is rerun on the kept baseline;
the earlier tries are kept as `bar2-planting-2.json`.

## Bar 6a: the widened switch (layer 6a, D522, D523 (2), D526)

Frozen 2026-11-27, before any run. Free, no AI. On Sonarr (`~/Projects/stangent-bench/sonarr-testmap`, coverage map in place, commit
`565c192`), `benchmark/tests-map/bar6a.py <clone> claims-class-sonarr.json <out> --stangent <stangent.dll> --kind change --max-planted 40 --seed 5 --jobs 4`:
1. `stangent tests check --kind change`: a verdict for each (change step of a main path, class that ran its line).
2. **False:** of those pairs whose class's test files hold a mock `Verify(` line naming the change line's own method
   (`_repo.Insert(s)` → `.Insert(`; not a `Times.Never` line, which asserts the change doesn't happen), those `runs-only`;
   at most 5%.
3. **Planted:** up to 40 seeded `checks` pairs; the class's test files weakened exactly as bar 2 (`bar2.weaken`), `tests check
   --kind change --only <file>`, put back; every counted planted copy must come out `runs-only`.
4. **Pass:** false ≤ 5% with at least one keyed pair, and every counted planted test caught. Rethrows (`--kind rethrow`) are
   run the same way and reported beside it, planted half only if any pair checks. One fix attempt if missed (D138).

**Result (D527, 2026-11-27):** 78 change places; planted 27 of 27 caught; false 4 of 27 by the frozen key, all four a test
verifying a different event through the same `PublishEvent`; with the change line's created type (`new X(`) also required in
the `Verify` line, 0 of 20. Counted met by the owner as the key's error (as D503 read bar 2). Results
`benchmark/results/2026-11-27-tests-6a/`.

## Bar 6b: the reader's areas (layer 6b, D523 (5), D530)

Picked by code before the paid run, frozen in `bar6b-areas.json` (SHA-256 `92eacc999f6de0908722db0be0422919368cb011baa6f6f907514f430514a942`):
in each clone, after 6a's `tests check --kind change` and `--kind rethrow`, `stangent flows build`, `stangent tests map`, then
`stangent tests read --map <id> --area 1 … --area N` (every area, no `--max-cost`: nothing paid) counts the pairs per area; the two
product areas (not `Shared` or `Unplaced`) with most pairs are the bar's. Sonarr 1 and 6, Kavita 2 and 22; 44 pairs. The paid run is
`plugin/scripts/tests-read-run.sh --max-cost <usd> --map <id> --area <a> --area <b>` in each clone (asked first); its kept answers are
then judged by a fresh read-only agent (≥ 95% of `read-checks` right, ≥ 80% of `read-doesnt`). Counts and the clones' `checked.json`
in `benchmark/results/2026-11-27-tests-6b/pick/`.

**The run (D531):** Sonarr counted 32 pairs, not 29: area 6 also gets 3 places it shares with areas 2 and 4 (a shared place goes
to the first area named; the all-areas count gave them to 2 and 4). Run as frozen, judged with the rest, reported both ways. The
clones' `checked.json` matched the pick's (Sonarr `afbf5201…`). Kavita stopped once after area 2 on a rounding bug
(`Math.Round(cap − spent, 4)` above what was left) and was resumed once. Reader $1.03. Judge (a fresh read-only agent per app):
`read-checks` 25/28 (89.3%; 92.0% without the extras), `read-doesnt` 19/19: **`read-doesnt` met, `read-checks` not**. Everything
in `benchmark/results/2026-11-27-tests-6b/run/`.

