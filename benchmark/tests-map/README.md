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
3. **Pass:** precision ≥ 0.95 and recall ≥ 0.80, on Sonarr (`~/stangent-bench/sonarr`, graph at `0bffefe`) and Kavita
   (`~/stangent-bench/kavita`, graph at `2d22536`).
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
