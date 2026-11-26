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
  grouped by class and project, plus every class deriving from one (NUnit runs a base fixture's tests under the derived
  class's name). Each runs under the runner's name: a nested class `Outer+Inner.`, a generic one `Fixture<` (its
  instantiations), else `Namespace.Class.`; the filter is "contains", so a namespace sharing a class's name can add lines
  (rare, accepted). Each project is built first with the repo's build arguments (`tickets.dotnetArgs`, plus
  `SolutionDir`, `NuGetAudit=false`, `EnableWindowsTargeting=true` unless set); a project that doesn't build makes its
  classes "not run", with why.
- **Parallel runs:** coverlet rewrites a test output folder's assemblies while a run lasts, so two runs of one folder at
  once corrupt each other (Kavita's first map: empty lines, crashed hosts). Each job slot runs from its own copy of the
  folder (`.stangent/coverage-runs/`, removed after), with `--test-adapter-path` at the coverlet.collector version the
  project references (its `build/<framework>` folder), since a copied folder doesn't carry the collector.
- **Each run:** `dotnet test <project> --no-build --filter "(FullyQualifiedName~<Class>.)&(<tickets.testFilter>)" --collect
  "XPlat Code Coverage"`, the repo's coverlet collector, with database migrations and test assemblies left out of the
  instrumentation (Kavita's migrations made one test take ~250 s instead of 8), the build's `-p:` properties repeated so
  `--no-build` finds the same output. Ten minutes at most a class. Passed and failed counts are summed over every summary.
- **The file:** `contract: test-coverage`, `version: 1`, the graph's commit, `grain: test-class`; `files`, the SHA-256 of
  every repo file instrumented; `classes`, each with `ran`, `failed` and the repo lines it ran as ranges (`"3-5,9"`);
  `partial`, lines run whose branches weren't all taken; `notRun`, each with why. Files are hashed before any test runs. A
  report naming files relative to a root it doesn't give (`./X/Foo.cs`, a deterministic `/_/src/X/Foo.cs`) is matched to the
  graph file by the shortest unique path suffix, never when two files share it.
- **An exit on its own condition's line** (`if (x == null) return;`) counts as run by a class only where that class took
  every branch on the line.
- **Known gaps:** a class that didn't run (timeout, build failure) takes nothing from the scenarios it would have covered,
  and those scenarios don't say so; `notRun` in the file and the command's output list them.
- **Read by:** `flows build` (each scenario's `testedBy`, `docs/flows.md`); a file whose hash no longer matches is "not
  measured since" the run's commit.
- **Prints:** `classes`, `ran`, `notRun`, `withFailingTests`, `filesInstrumented`, `jobs`, `seconds`; progress on stderr.

## `stangent tests check` (D492, D497, D498)

For each exit a test class runs (layer 1), switch the exit off in a scratch worktree and run the class: the class **checks**
the exit when it then fails, and only **runs** it when it still passes. Free, no AI. Needs `.stangent/coverage.json`.

| Option | Meaning |
|---|---|
| `--jobs N` | scratch worktrees at once (default 2; each builds the app) |
| `--only <text>` | only exits whose file or flow id contains the text |
| `--max N` | only the first N exits |

- **The switch:** a `throw` exit's value is wrapped, `new global::System.InvalidProgramException("stangent: switched off",
  <value>)` (D498): the throw found outside strings and comments, the exit's own type when a line has several. Any other
  exit's innermost `if` is wrapped never to fire, `!object.ReferenceEquals(null, null) && (…)` (a call, so no
  unreachable-code warning), only when it guards the exit alone (D499). Not switched, `cant-switch-off` with why: a bare
  rethrow, an `else`/`unless` exit, a `catch`/`case` condition, a condition declaring a variable, one guarding more than the
  exit or not written once on its line (D489 (2)'s AI step takes those later).
- **A throw whose error the app itself catches** (its type, or a base type other than Exception and SystemException, named
  in a `catch` in non-test code) isn't wrapped: the wrapper would escape that catch (D500, Sonarr `RssParser.cs:72`); it
  falls back to the condition switch when its `if` guards it alone. Every switched file starts with `#pragma warning
  disable`, so a repo's style rules built as errors (Sonarr's SA1119) never make a switch "not compile".
- **As is first:** each class runs unswitched in its slot; `checks` means it passed as is and failed switched (D499).
- **Where:** one `git worktree` per slot under `.stangent/switch-off/run-<pid>-<ticks>/` at HEAD, plus the checkout's changed tracked files
  (a pinned `global.json`) and untracked code and build files; each project must build there unchanged first, or its pairs
  are `not-run` (never a verdict). One file edited at a time, built with the repo's arguments, the class run with the
  repo's test filter, the file put back; worktrees removed at the end.
- **Verdicts** (`specs/tests/checked.json`, contract `test-map` v1): `checks`, `runs-only`, `cant-switch-off`,
  `doesnt-compile` (the switched code doesn't build), `fails-today` (a test in the class fails before any edit, from the
  coverage run), `not-run`; each with `assertNamesError` (a test file's assert line names the exit's error type, D489 (1)),
  the exit file's hash and a fingerprint of the exit's file, the class's files and every file its coverage run went
  through; only `checks`, `runs-only` and `cant-switch-off` are reused, until the fingerprint changes. A scoped run (`--only`,
  `--max`) keeps the verdicts it didn't revisit, for places a class still runs. Crashes and timeouts are `not-run`.
- **Read by:** `flows build`: each scenario's `testedBy.checks`, only from verdicts made on the exit's file as it is now;
  the Markdown adds ", N check it".
