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
| `--kind K` | only one kind of target: `change` (main paths' change steps, D522), `rethrow`, or an exit kind (`throw`, `return`, …) |

- **The switch:** a `throw` exit's value is wrapped, `new global::System.InvalidProgramException("stangent: switched off",
  <value>)` (D498): the throw found outside strings and comments, the exit's own type when a line has several. Any other
  exit's innermost `if` is wrapped never to fire, `!object.ReferenceEquals(null, null) && (…)` (a call, so no
  unreachable-code warning), only when it guards the exit alone (D499). Not switched, `cant-switch-off` with why: a bare
  rethrow in a `catch` naming no variable, an `else`/`unless` exit, a `catch`/`case` condition, a condition declaring a
  variable, one guarding more than the exit or not written once on its line (D489 (2)'s AI step takes those, layer 6b).
- **Rethrows (D522):** a bare `throw;` inside `catch (T name)` becomes `throw new …InvalidProgramException("stangent: switched
  off", name);`, as D498 wraps a thrown value; the enclosing catch is found by walking out through the blocks above it.
- **Main paths (D522):** a main path has no condition, so each of its change steps (a save, a message sent, work queued, a file
  written or deleted, a push, an outside call; C# only) is skipped instead, `if (!object.ReferenceEquals(null, null)) { … }`,
  when it is a statement of its own: a call whose result isn't used (`await` allowed, possibly over several lines), not a
  declaration, assignment, returned value or keyword statement, not continuing another statement, nothing else on its line.
  Only the classes coverage saw run that line run against it (Sonarr's Add a series: 43 classes ran a line of the flow, a few
  ran the save). A `catch` exit isn't switched: turning a catch off lets the error escape, which fails every test passing
  through, so it would call a test that checks nothing a checker (D526).
- Every switched file starts with `#pragma warning disable`, so a repo's style rules built as errors (Sonarr's SA1119)
  never make a switch "not compile". A throw whose error the app catches is still wrapped (D500's exception was reverted,
  D503): an app catch-all that turns every error into the type the test asserts absorbs the switch (Sonarr
  `NzbValidationService.cs:62`), a known limit.
- **As is first:** each class runs unswitched in its slot; `checks` means it passed as is and failed switched (D499).
- **Where:** one `git worktree` per slot under `.stangent/switch-off/run-<pid>-<ticks>/` at HEAD, plus the checkout's changed tracked files
  (a pinned `global.json`) and untracked code and build files; each project must build there unchanged first, or its pairs
  are `not-run` (never a verdict). One file edited at a time, built with the repo's arguments, the class run with the
  repo's test filter, the file put back; worktrees removed at the end.
- **Verdicts** (`specs/tests/checked.json`, contract `test-map` v2; a v1 file is still read): `checks`, `runs-only`, `cant-switch-off`,
  `doesnt-compile` (the switched code doesn't build), `fails-today` (a test in the class fails before any edit, from the
  coverage run), `not-run`; each with `assertNamesError` (a test file's assert line names the exit's error type, D489 (1)),
  the exit file's hash and a fingerprint of the exit's file, the class's files and every file its coverage run went
  through; only `checks` and `runs-only` are reused, until the fingerprint changes; a `cant-switch-off` is judged again each run (no build, D529). A scoped run (`--only`,
  `--max`) keeps the verdicts it didn't revisit, for places a class still runs. Crashes and timeouts are `not-run`. A reader's
  verdict (`read-checks`, `read-doesnt`, `tests read` below) stays until `tests check` reaches `checks` or `runs-only` there,
  which replaces it (D18, D528 (3)); a place code never looks at (a handler) keeps it.
- **Read by:** `flows build`: each scenario's `testedBy.checks`, only from verdicts made on the exit's file as it is now;
  the Markdown adds ", N check it". A main path's `checks` are filled only when every measured change step of the flow has a
  `checks` verdict; `testedBy.changes` (`of`, `checked`) says how far it got, and the pages show "checks 1 of 2 changes".
  A reader's `read-checks` counts like `checks` (D523 (4)), listed in `testedBy.read` (class and place).

## `stangent tests pick`: the tests one change needs (D486, D519)

```bash
stangent tests pick --base main              # the working tree against main (untracked files included)
stangent tests pick --base main --head HEAD  # two commits
```

**From the merge base (D586, Phase 7):** the change is read from where the head left `--base` (`git merge-base`), as `pr
review` does, so a `main` that moved on since the branch left it doesn't show its own new commits as the change, undone, and
pick tests for them. `base` is then the merge base; `baseRef` the `--base` given; `fromMergeBase` false when git has none (a
shallow clone), and then it's read from the base's tip.

The graph and `.stangent/coverage.json` should describe the base: the diff's old side finds the changed points there
(graph `AtLines`), and coverage's lines are read only for a file whose hash matches the base's text ("measured").

- **Level 1, targeted:** test classes coverage saw run any line of a changed point (a method, or its type for a change
  between members; a change outside every point of a measured file, such as a `using` line, picks the classes that ran
  the file); in an unmeasured file, the test cases the graph's impact walk reaches. **A changed test file** picks its own
  classes (the graph's types, so nested and generic fixtures match coverage's ids), every class deriving from them (Sonarr's
  abstract `DbTest`: 44 fixtures), and the test cases the impact walk reaches from its changed lines (a helper tests call);
  a class new at the head runs as itself.
- **Level 2, related:** classes that ran the changed points' direct callers, counted through interfaces (what calls an
  interface or base method that dispatches to the point: DI code never runs a line of the interface). The graph's impact
  walk is used only where coverage can't speak: its test reach is wrong past interface dispatch (D495). On a one-line
  change to Sonarr's `ParseQuality`: 42 classes, 28.9% of the suite.
- **Level 3, the full suite,** when a rule fires, named with its file or point: build or package (`*.csproj`, `*.props`,
  `*.sln`, `package.json`, a lock file, `global.json`), migration or schema, startup or configuration (`Program.cs`,
  `appsettings*.json`, `*.config`, a changed line registering services; migration folders singular or plural, a `.sql`
  file, a `DbContext` or model snapshot), access check (an `auth` fact on a changed point,
  D518's role rules among them, or a changed line naming `[Authorize]`, a policy, a role or a claim), hub (20+ direct
  callers, or run by 20%+ of the test classes).
- **Blind spots raise one level** only where coverage can't speak and the graph is unsure: a changed point in an unmeasured
  file with a graph blind spot or a guessed line into it, a code file the graph doesn't know (new, or the graph built at
  another commit), a test file none of whose classes ran, or a changed file nothing reads (a `.resx`, a binary). Docs and
  images raise nothing. A raise adds the related tests, so it adds nothing when there are none.
- **Output:** contract `test-pick` v1: `level` and `run`, `rules`, `blindSpots`, `changed` (each file, measured or not,
  its points), `targeted` and `related` (class, its tests, why), `graphTests` (cases coverage doesn't hold: TypeScript, or a
  class it never ran), `counts` (tests per level, picked, suite, share). Free, no AI.
- **What a pick runs (D609):** `TestPick.Runs` is the one reading of a pick, used by `ci tests` and by the PR review's
  "Tests to run": level 3 the full suite; else the targeted classes, the related ones at level 2, and the class of each C#
  case in `graphTests` (with no coverage, every test the code map reaches is there); no class but blind spots, the full
  suite (D606). The pick's `summary` counts those classes too ("and N more test class(es) the graph reaches").
- **Class grain** (coverage's): a pick runs whole classes. TypeScript tests aren't in coverage; frontend changes rest on the
  graph. The full suite still runs on merge or nightly (D486 (5)).
- **Paths:** spaces, non-ASCII names, binary files (seen from git's name list) and a stangent root below the git top.
- **Bar 4 (D520, D521), met:** `benchmark/tests-pick/` replays past commits: Sonarr 11 cases, 32 of 32 broken tests picked
  at 8.2% of the suite on average; Kavita 2 cases (its newer commits applied forward and the few old ones that undo
  cleanly), both picked, both the full suite for good reasons (a seed every database test runs; an access-attribute test
  only the access rule reaches).

## `stangent tests map` and `tests answer`: the PM's test pages (D487, D488, D491, D506)

Free, no AI, no graph: reads the committed flow files (with `testedBy`, so run `flows build` after `tests coverage` and
`tests check`), `specs/areas.yaml`, `specs/tests/checked.json`, each `specs/fsd/<doc>/truth-map.json` and
`specs/tests/answers.yaml`, and writes `specs/tests/index.md` plus `specs/tests/<area>.md` (the area's folder slug). Generated,
committed, never read back; pages of areas gone are removed.

- **Per path** (a flow's main path and each exit): ✅ **checks** (a class's switch-off verdict is `checks`), 🟡 **runs** (a class
  runs it, none checks it), ❌ none, ⚪ not measured with why. A main path is ✅ when each of its change steps is checked (D522), else 🟡 with "checks k of n changes". An
  assert naming the exit's error is a note beside 🟡, never ✅ by itself (D502 (4), D506 (2)).
- **Kinds, suggested by code:** 🔒 an exit refusing access (401/403, `Unauthorized`, `Forbid`, `Challenge`, a role, privacy or
  `…Access(` filter, an error type naming access or permission, a redirect to sign in); 💼 a flow that saves, deletes, writes a
  file, queues, pushes or calls outside; 🖥 the rest.
- **Role rules from the graph (D518):** when a graph is built, each endpoint the flow starts at or runs (`runs …` steps) whose
  `[Authorize]` names roles, or a policy whose name speaks of roles, admins or permissions, adds a 🔒 path: "only users meeting
  policy RequireAdminRole may run ChapterController.UpdateChapterMetadata", at the endpoint's line. ASP.NET refuses before the
  app's code runs, so the flow file has no exit for it and coverage can't show a test for it: always ⚪ not measured. Listed
  under "Who may do it" on both pages; not one of the writer's items, so it changes no picks or kept words. A sign-in-only
  policy (Sonarr's `UI`) adds nothing. Kavita: 123 such paths across 9 areas; Sonarr none.
- **Shared checks:** an exit place in 10 or more flows is listed once on the index ("Checks many flows share"); each flow says
  "+ N shared checks". Exits of one flow with the same outcome are one line ("throws SkyHookException (3 ways: …)"); every exit
  is in the flow's "For developers" list. Shared code (`kind: shared`) shows only when it has exits, below the area's flows.
- **The page:** the area's call and counts; "Who may do it, not checked by a test" on top (🔒 paths not ✅, shared ones named);
  then each flow numbered `<area>.<n>` with who starts it, its call, the spec sentence and ruling where a truth map links it,
  its paths and up to three classes.
- **Counts** take a shared check once. A grouped line shows its weakest way's mark.
- **Answers:** `stangent tests answer <n> critical|important|not-needed|clear --map <id>` (`--map` required) (a feature `S-0025` or `feature:Email`, an area `3`, a flow `3.7`) writes
  `answers.yaml` (`sections:` and `features:` by id, `areas:` by name, `flows:` by id), refusing an old map id, an unknown number or call. `tests map` refuses an
  `answers.yaml` naming an area or flow that's gone (`answers_stale`, each listed). Who and when from `git blame` once committed.
- **Which section a behaviour looks like (D755, `TestPages.Fits`; one of the rules `stangent groups` goes by, `docs/groups.md`), when no sentence links to it:** by code, the first that answers (D761: after the code folder, a tab titled exactly as one section):
  the review placed it there; its screen's code folder is one that section's findings cite (or where a behaviour it links
  starts); it opens the page only that section is about; its screen, then its area, has the section's name (singular or plural,
  without "details", "page", "screen"); more than half its area is that one section's. At most three sections, all named; a
  heading with no text of its own is never one. A suggestion is never a link and counts as nothing until a sentence is written.
- **A feature's rank (D757, D768):** `stangent tests answer S-0025 critical --map <id>` (`"shop S-0025"` when two FSDs have that id) for an FSD section,
  `"feature:Email"` for a feature the FSD has no section for (its name, `"Devices (Settings, under Account)"` when two share it, or its id), written into `answers.yaml`'s
  `sections:` and `features:`. It covers everything `stangent groups` puts in that feature (`docs/groups.md`); refused for one nothing belongs to. **Which rank counts:** a
  behaviour's own, else the most serious of the sections whose sentences link to it, else its feature's (one the PM put into the FSD keeps its rank until the section has one),
  else its area's, given before ranks went by feature or for what has none. The paid steps take the behaviours whose own rank counts, never the whole area a ranked one touches;
  code's suggestions (D743) go by feature too. An area named with `--area` comes whole; a section named with `--section` (D759) comes alone, all of its feature, whatever is ranked
  or suggested (not with `--area`). The index lists them under "By feature".
  `/stangent:tests` turns the PM's words into these calls. The spec view's index links here once the pages exist. The
  dashboard's Test coverage page (D708, `docs/dashboard.md`) gives the same answers from the browser and commits them.
- **Two pages per area (D507, D508):** `specs/tests/<area>.md` is the PM's (next section); `specs/tests/dev/<area>.md` is the page
  described above, for developers, plus each flow's six edge-case kinds with the facts and lines behind them.

## `stangent tests words` and `words-check`: business words and edge cases (D507, D508, D512, D513)

Layer 5 with D507's wording. Paid, D60's three parts, run by `plugin/scripts/tests-words-run.sh --max-cost <usd> --map <id> [--area <n>]… [--section <id>]…`.

- **Which behaviours:** start flows (not shared code) in areas ranked critical or important, plus areas named with `--area`;
  D743: also areas the PM hasn't ranked whose suggestion (D709) is Critical or Important (an area ranked Not needed stays out),
  only when no `--area` is named (D752), so a big app is worded one area at a time. `--section S-0025` words that section alone (D759).
  `tests fill` and `tests read` still take ranked areas only. An entry worded before version 4 is worded again, so its cases
  get weights.
- **Code picks per behaviour** (`TestCases`): **B** its start, the start's own branches with their conditions, and what it changes (with conditions, unless made in several branches); **A** who may start it; **H1…** its own exits
  grouped by outcome, 🔒 first, at most 8 (the rest counted on the developer page); **G1…** guards that handle a kind without an
  exit, one per kind of guard (a check before saving, input rules, an exists check, a filter skipping what's there, a button
  turned off while it works, a role or privacy rule).
- **Six kinds, fixed numbers:** E1 the same thing added twice, E2 empty or too much input, E3 another user's data, E4 a role that
  shouldn't get in, E5 something that no longer exists, E6 the same action twice, fast. Each is `impossible`, `handled` (by an H
  or G, never proposed) or `open` with its facts:

  | Kind | Possible when | Handled by |
  |---|---|---|
  | E1 | it saves | every save guarded: a check rule naming unique, duplicate or already (all saves), or its own thing's `…Exists`; an exit naming those or 409; a filter (`Except`, `Distinct`, `Any(`, `Exists(`, `ContainsKey(`, `Contains(` in an `if` or `Where`, "already") between the handler's start and the save; saved only when none exists (its own `if` that the thing is null or empty) |
  | E2 | an input is text (title, name, path, url, …), a list (`…Ids`) or a search term, or a signed-in user sends the request (D512: its query isn't always in `inputs`) | an input rule (`NotEmpty`, `Matches`, `IsValid…`, …) on such an input; an exit throwing a validation or argument error, or answering 400 on that input |
  | E3 | an input or its address takes an id (`{id}`, not `{base}`), or a signed-in user sends the request, and a table it reads or saves holds per-user data (user, account, member, owner, profile, tenant) | a 🔒 exit deciding access (an access call, a user id compared, an access filter); a 🔒 privacy or access check on its way, shared or not; a privacy or access filter on who may start it |
  | E4 | a signed-in user starts it and the app has a role rule (with the graph: an access rule naming roles or a role-like policy) | a named role or policy (`Roles =`, `Policy = "…"`, `IsInRole`, admin), not the app's fallback policy |
  | E5 | an input or its address takes an id, or a signed-in user sends the request | an exit answering NotFound or throwing a not-found error; a check naming `…Exists` on something else |
  | E6 | it saves or queues, and its button stays clickable (no disabled, spinning or loading binding on the start element) or E1 is open | both closed |
- **The graph (D512 (6), D514):** when one is built, the gates also read it: each handler's own parameters as inputs (query
  parameters the flow file misses), a dedupe inside what a save or queue calls (an equal lookup, an upsert, a filter) as a guard
  for E1 and E6, and E4 impossible when no access rule names a role or a role-like policy. Without one, `tests map` and `tests
  words` say so (`graph`).
- **The writer** (`stangent-case-writer`, D512): reads the repo with Read, Grep and Glob (its `.stangent/` and `.git/` refused, the
  read-only hook, 40 turns, the run's cap). One line per item, and one answer per open kind: `case` (what could go wrong, `why`
  it is unhandled, the lines it looked at), `handled` (what the app prevents; the first line is the one that does) or `none`
  (a plain reason). Every answer cites 1–6 `looked` lines, each `path:line` with a quote.
- **Code checks (D513):** D416's line check on each text (quotes count as context); an answer only for an open kind, one per
  kind, every open kind answered; every cited line inside the repo, existing, holding its quote (10+ characters, whitespace
  squashed) on it or within two lines; a `case` or `handled` cites at least one line on the flow's way (files the flow file
  cites, files its linked flows cite, and files of graph nodes within 3 calls of its points); a `case` citing a line that is a
  known guard for its own kind is refused (E1 a filter or duplicate check, an upsert or unique index; E2 an input rule or
  null-or-empty check; E3 an access or privacy check; E4 a role, policy or `Forbid`; E5 not found; E6 a busy binding, a lock
  or debounce, or E1's list). One retry; then a failing line keeps the code's label, marked, and a failing or missing answer
  is dropped and counted. Words in `specs/tests/words.json` (contract `test-words` v4, D741; v2 and v3 read and carried; a v1 file is ignored), reused while a
  flow's picks and kinds hash the same.
- **Weights and short names (D717, D741, D742):** the writer gives each `case` and own case a `weight`, serious or minor, with a
  plain `weightWhy`; code refuses a case without them (one retry, as any problem). Shown until the PM decides: "looks serious" for
  E3 and E4 by code ("It lets someone past an access rule."), else as the writer says, with the reason; the PM's call replaces it (D774). Each behaviour also gets a short `name` (at most 8 words, no code names, not its B
  line cut off); one that fails twice is left out and the page keeps the code's name.
- **The PM's page:** per behaviour its line as the heading, who starts it, its call and spec sentence; **What the app does**: the
  usual way and each handled case marked ✅ tested / 🟡 partly tested / 🟡 read, not proven (D534) / ❌ not tested / ⚪ not measured, each rule
  with its tag set by code (D715: Access, Input check or Business rule), guards "handled in
  code, not measured"; **Edge cases**: each `case` numbered `<area>.<flow> E<kind>` with the PM's answer, then the
  kinds already handled and by what (a writer's `handled` marked "found by the writer, line checked by code"), then the kinds
  judged no real risk. The developer page lists every answer with its lines and reasons. Unworded behaviours show the code's labels, marked, and the command that words them.
- **The writer's own cases (D634):** beside the six kinds, the writer may give `free`: up to 3 cases per flow that no kind
  covers (a step in the wrong state, money, dates, an outside service failing, two people editing, a limit), each a `name`
  (≤ 80 characters), `text`, `why` and 1–6 `looked` lines. Code checks them in order and keeps the first 3 that pass (3 new
  ones each time a flow is worded; answered ones are carried beside them), the rest dropped and counted (never sent back); the
  name and text pass the line check (no code names); every cited line exists and holds its quote, one on the flow's way;
  refused when its name reads as one of E1–E6 (each kind's plain words, narrow on purpose: "charged twice", "duplicate
  record", "empty title", "too long a name", "another user's", "without the role", "not an admin", "was deleted",
  "double click", "clicked twice", …) or repeats one of its own on the flow, answered or not. One retry, as the
  kinds. Kept in `words.json` (contract `test-words` v3; a v2 file is read and carried into v3, its flows worded again on the
  next paid run so they get own cases) with a permanent number `n` (`X1`, `X2`, …) and the flow's `freeNext`: a number is
  never reused. When a flow is worded again, its own cases the PM answered are carried (each line re-checked, `stale` when one
  no longer holds its quote, shown ⚠) and listed in the writer's input as never to propose again; unanswered ones are
  replaced and their numbers retired. The PM's page lists them under the six in **Edge cases**, marked "the AI's own
  case: lines checked by code, not gated by a code fact"; the developer page lists each with its why and lines.
- **One rule's priority (D773):** `rules:` in `answers.yaml`, `'flow:<id> rule <the code's words>': critical|important|not-needed` (the usual way is `rule the usual way`, a guard `rule guard: …`), given from the
  dashboard (`tests answer "7.1 R3f2a91bc" critical`, the tag a hash of the key). `tests fill` takes critical, then important rules before its own order, gives "not needed" none, and takes a marked rule alone when nothing
  ranks its behaviour. One whose words left the code is listed by `tests map` (`rulesGone`).
- **Edge-case answers (D774):** `stangent tests answer "3.7 E6" critical|important|not-needed|clear [--note "should be once"] --map <id>`, or `"3 E6"` for the kind across the area (a flow's own answer wins).
  Critical or important: a real problem the app doesn't handle, shown as "critical, not handled"; not-needed (or "fine"): fine as it is. Kept under `cases:` in `answers.yaml` (`'flow:<id> E6': critical 'note'`,
  `'area:<name> E6': not-needed`). Answers from before are read: `gap serious` as critical, `gap` as important, `fine` as not-needed. Refused where the page shows no such proposal. The writer's own: `"3.7 X1"` on its
  flow only; `"3 X1"` and an `area:… X1` line are refused, as each is its own kind. Nothing downstream turns one into a test or a fix yet (D636; layer 7 fills tests only for what the app already handles).

## `stangent tests read` and `read-check`: an AI reads what code can't switch off (D522, D523, D528)

Layer 6b. Paid, D60's three parts, run by `plugin/scripts/tests-read-run.sh --max-cost <usd> --map <id> [--area <n>]… [--section <id>]…`. Needs
`.stangent/coverage.json`, a built graph and, for exits and changes, `tests check`'s verdicts.

- **Which paths:** in areas ranked critical or important, plus those named, each 🟡 path code can't switch off: an exit or a main
  path's change step whose verdict is `cant-switch-off` or `doesnt-compile` (catch exits among them, D526; a change whose result is
  used), and the main path of a flow that changes nothing (not shared code's: it is no behaviour and has no handler, D530; its
  exits still go). A 🟡 exit with no verdict isn't sent: the run counts it (`unchecked`)
  and says to run `tests check` first. A place many flows share goes once, with the first area that has it.
- **Pairs, at most 5 a path:** for an exit or change, the classes left to the reader there that coverage saw run its line; for a
  read-only main path, the classes that ran its server handler's own `return` lines or last line (the handler: the flow's start
  when it is a C# method, else each action a `runs …` step reaches; the verdict sits on the handler's first line). Those whose
  test files name the method holding the place come first, then by name; the rest are counted as `cut`. A pair with a code
  verdict (`checks`, `runs-only`) is never sent; a reader's verdict is reused while D499's fingerprint (the place's file, the
  class's test files, inherited ones too, and every file its coverage run went through) stays the same.
- **Without `--max-cost`** nothing is paid: the pairs are counted per area (`byArea`, with each area's paths by kind); bar 6b picks
  its two areas per app from this count (D523 (5)).
- **The reader** (`stangent-check-reader`, Sonnet 5.5 medium pinned in the benchmark clones' `stangent.yaml`): Read, Grep and Glob
  inside the repo (`.stangent/` and `.git/` refused), the read-only hook, 30 turns, **one call per area**, each capped at what is
  left of `--max-cost`. Per pair: `checks` with the test method (`test`), its assert line (`at`, `path:line`) and the line's text
  (`quote`) and what that assert would see if the path did nothing (`ifBroken`, one sentence, D532: the reader is told to
  trace both sides of the assert, so one that passes anyway is `doesnt`), or `doesnt` with one plain reason (`why`).
- **Code checks (`tests read-check`, the current area):** a `checks` is kept only when the quoted line is inside a test method of
  that class (the graph's test cases, a base class's included) named by `test`, holds the quote (whitespace squashed), is an assert
  (a call, its comment and strings left out: `Assert…` with `.`, `(` or `<`, `assert(`, `Should…(`, `Verify…(` but not Moq's
  `Verifiable()`, `Expect…(`, `expect(`; or a call to a helper in test code, not a test case, that asserts: the class's own or a
  base's when called bare, one declared in the named class when qualified), and coverage still shows the class running the path, and `ifBroken` is one line (kept in the reader's output only); a `doesnt` needs one sentence. Every pair
  answered once. One retry for the area's failing pairs (the good ones kept at once); then a pair failing again stores nothing,
  stays 🟡 and is counted (`failed`), and goes again next run. Then the next area.
- **Stored:** `read-checks` / `read-doesnt` in `specs/tests/checked.json` (`test-map` v2), replacing the pair's earlier verdict,
  with the place's file hash, the fingerprint, and a `quote` (`test`, `at`, `line`) or the reason in `why`. AI output, kept (D18).
- **Shown** after `flows build` and `tests map`: a scenario's `checks` include the read ones only while the verdict's fingerprint
  still holds (with a built graph; a changed test is ✅ no more and is read again), `testedBy.read` names the places resting only
  on reading; the
  flow's Markdown says "N check it (M by reading the test, not seen failing)"; the pages mark such a path 🟡 "read, not proven",
  never ✅ (D534: bar 6b missed twice, D531, D533); the index counts them as "🟡 read N", `tests pages`' result as `read`; the
  developer page says "read as checked by" and quotes the test and its assert line.

## `stangent tests fill` and `fill-check`: gap tests (D525, D535)

Layer 7. For the paths no test proves, the test writer writes one test each that **passes today and fails with the path
switched off**, on a branch of its own per area; code checks each, a developer reads and merges. Nothing is pushed (D347).

```bash
stangent tests fill --map <id> --area 7                             # free: which paths get a test, which can't, per area
plugin/scripts/tests-fill-run.sh --max-cost 4 --map <id> --area 7   # paid: the writer per area, then fill-check
```

**Which paths (`TestFill.Pick`).** Areas ranked critical, then important, then those named with `--area`. In each, the ❌
paths, then 🟡 (`runs`, then `read`: a check only read proves nothing, D534), only where code can switch the path off now:
an exit by layer 2's switch (`SwitchOff.Switched`: the condition never true, the thrown error wrapped in another type, a bare
rethrow wrapped), a main path by skipping its first change step (a save, a message, queued work) that no class checks yet
(D522). A place whose switch was seen not to compile (`doesnt-compile`) is not sent. Every other ❌ or 🟡 path is listed
"no test written: nothing code can switch off to prove it", with why (a role rule, D518; a condition past an `else`; a
declaration; a flow that changes nothing). A place goes to the first area that has it, so a shared check is written once.

**One run per section or area (D759).** A behaviour goes with the section named by `--section`, else the section or feature (D768) whose rank it
takes, else its area (an area named with `--area` stays whole). A section's folder and branch are its document and permanent id
(`stangent/tests-kavita-fsd-s-0029`), so a new number or title changes nothing. A run already there is left alone and listed
(`held`) while the others go on; `fill_exists` when it was named or nothing else is left. `--replace` starts again only what is
named, or the one run there is (`replace_which` otherwise).

**Order.** Rules the PM marked critical, then important (D773); then the 🔒 list, each flow's main path, its own exits, shared checks last; within a group ❌ before 🟡, and a grouped
"N ways" line's first way before any line's second; then the page's flow order. `--max` paths per area (default 8); the rest
are counted as left for a later run.

**Without `--max-cost`** nothing is made: the result lists per area the paths (`P1 🔒 ❌ file:line name`), the ones with no
test and why, and the command to run. **With it**, the checkout must have no tracked change (`dirty_base`), and each area
gets the branch `stangent/tests-<area slug>` in a worktree at `.stangent/tests-fill/<slug>/worktree` from HEAD, as
`fix start` makes one (`stangent.yaml` and the graph copied in). The writer's input
(`.stangent/tests-fill/<slug>/input.md`): the gap-mode instructions, the test targets (unit and integration only) with their
build and test commands, the services (`tests.services` in `stangent.yaml` once a developer confirms it; compose files or an
Aspire AppHost found are named), the repo's committed skills, and per path its PM words (layer 5's line where worded), place,
line, condition, how code switches it off, and up to three test classes that run it today (else those coverage saw run its
method).

**The writer** (`stangent-test-writer` in gap mode, schema `tests-fill-output.v1.json`) runs in the area's worktree: it reads
there, edits only the targets' test folders, runs only their build and test commands; 80 turns, capped at what is left of
`--max-cost` (rounded down to the cent). It answers per path one test (`path`, `target`, `testFile`, full `testName`, `why`)
or `gaveUp` with one sentence (a miss, not retried).

**`fill-check`'s checks, in order:** the schema; each test an open listed path, one per path; a target in the input whose
folder and pattern take the file, which exists and declares the test's class; no existing test or file changed
(`ExistingTests`, D447); no mock in an integration target's file (D426 (2)); three passing runs on today's code (D477); then
the path switched off in the worktree, the new test run alone, and it must fail (on an assertion or an error, as layer 2
counts a class failing; a switched build that doesn't compile proves nothing). The switched file is always put back. Kept
tests stay; the others go back to the writer once (`feedback.md`, `previous-output.json`). After that, a still-failing test is
**dropped with its file** (every file its test was written in on either attempt: a new file deleted, an existing one put back), together with any kept test in that same file; a kept test whose file changed after its proof is dropped too. The tests of one target share one build, so one that doesn't compile fails the others that attempt (known risk, D535 (10)).

**Kept tests** (and any new helper file in a target's folder) are committed on the area's branch, `test: fill <area> (<n> paths)`, with a `checks` verdict each in that
branch's `specs/tests/checked.json` (the path's place, the new class, a fingerprint of the place's file and the test file), so
the verdicts arrive with the tests when the branch is merged. `.stangent/tests-fill/<slug>/report.md` lists each kept test
("passes today, fails when line 78's check is switched off"), each dropped or given-up path with why. The developer reads it
in `/stangent:tests` and merges the branch in their own pull request; then `tests coverage`, `flows build` and `tests map`
show the new tests. State: `.stangent/tests-fill/state.json`, each area's stage in `history.jsonl` (`tests-fill-run`).
