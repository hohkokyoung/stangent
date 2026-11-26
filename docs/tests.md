# Tests (Phase 5)

Phase 5's commands: which tests run each part of the app, and later which check it (D485–D495, `phases/5-testing.md`).

## `stangent tests coverage` (D495)

Runs every C# test class the graph holds once, alone, with line coverage, in parallel, and writes `.stangent/coverage.json`
beside the graph (not committed; Phase 7's full run refreshes it).

| Option | Meaning |
|---|---|
| `--jobs N` | test classes run at once (default: half the processors) |
| `--max-classes N` | only the first N classes, for a quick look |
| `--only <text>` | only classes whose name contains the text |

- **Which classes:** the graph's test cases (`TestCases.Find`: a method with a test attribute anywhere in its attribute list),
  grouped by class and project. Each project is built first with the repo's build arguments (`tickets.dotnetArgs`, plus
  `SolutionDir`, `NuGetAudit=false`, `EnableWindowsTargeting=true` unless set); a project that doesn't build makes its
  classes "not run", with why.
- **Each run:** `dotnet test <project> --no-build --filter "(FullyQualifiedName~<Class>.)&(<tickets.testFilter>)" --collect
  "XPlat Code Coverage"`, the repo's coverlet collector, with database migrations and test assemblies left out of the
  instrumentation (Kavita's migrations made one test take ~250 s instead of 8). Ten minutes at most a class.
- **The file:** `contract: test-coverage`, `version: 1`, the graph's commit, `grain: test-class`; `files`, the SHA-256 of
  every repo file instrumented; `classes`, each with `ran`, `failed` and the repo lines it ran as ranges (`"3-5,9"`);
  `notRun`, each with why. A report naming files relative to a root it doesn't give is matched to the one graph file whose
  path ends with that name.
- **Read by:** `flows build` (each scenario's `testedBy`, `docs/flows.md`); a file whose hash no longer matches is "not
  measured since" the run's commit.
- **Prints:** `classes`, `ran`, `notRun`, `withFailingTests`, `filesInstrumented`, `jobs`, `seconds`; progress on stderr.
