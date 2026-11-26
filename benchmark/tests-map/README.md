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
