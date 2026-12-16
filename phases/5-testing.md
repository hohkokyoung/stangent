---
phase: 5
name: testing
status: done
consumes: { store: 1, cli-conventions: 4, code-graph: 7, flows: 9, rulings: 2, truth-map: 3, ticket-bundle: 3 }
provides: { test-map: 5, test-words: 4, test-pick: 1 }
---

# Phase 5: the app as a whole, and the tests each change needs

**Grilled 2026-11-26 (D485–D494).** Status: layer 1 built 2026-11-26 (`9d04cf2`: `TestedBy`, test cases only, `flows` v7 / file version 6); bar 1 failed on the graph (D495: Sonarr 0 of 146); **the coverage fix passed where measurable** (D496: precision 95/95 and 9/9). Layer 2 built (D497–D499); bar 2 failed by one planted test (D500), the fix attempt worse (D501); the rethink (D502) traced the miss to the harness's planting; on the fixed planting **bar 2 passed** (D504: planted 39/39, false 2/63). Layer 3 built and fresh-checked (D506); bar 6's first read not met: D507 reorders; layer 5 with business wording built (D508), free parts tested; the paid retry met its bar (D516); D518 marks role rules 🔒 from the graph; layers 3 and 5 committed. **Layer 4 built (D519) and past bar 4 (D520, D521):** `stangent tests pick`, level 1 from coverage; Sonarr 32/32 broken tests picked at 8.2% of the suite, Kavita 2/2. **Layers 6–7 planned 2026-11-27 (D522–D525):** the switch widened to change lines and rethrows before any AI (catches dropped, D526); the AI reads only what's left; gap tests by the test writer on `fix start`'s branch, only for paths code can switch off. **6a built and past bar 6a (D527:** planted 27/27, false 0/20 on the type-aware key; the frozen key's 4/27 were tests verifying another event). **6b built with fakes (D528):** `tests read` / `read-check`, `stangent-check-reader`, `test-map` v2; fresh-checked, its fixes made (D528 (9), D529); bar 6b's areas picked by code (D530: Sonarr 1, 6; Kavita 2, 22; 44 pairs). **Bar 6b's paid run (D531): `read-doesnt` met (19/19), `read-checks` not (25/28, 89.3%; under 95% with or without Sonarr's 3 extra pairs)**; reader $1.03; one fix attempt (D532: trace the assert with the path doing nothing, `ifBroken` required); **after it still not met (D533: 25/27, 92.6%; `read-doesnt` 20/20)**: the old 3 overclaims fixed, 2 new ones (a crash taken for an assert); **D534 (owner): D532's reader kept, read checks shown 🟡 "read, not proven" on the pages, never ✅.** **Layer 7 built with fakes (D535):** `tests fill` / `fill-check`, `tests-fill-run.sh`, the writer's gap mode; fresh-checked, its fixes made, committed (`7baee02`); bar 5's sample frozen (D536); **bar 5 met (D537): 14 of 16 paths end with a kept gap test (Kavita 6/8, Sonarr 8/8), 0 dropped, no existing test changed, $0.93.** End-of-phase report written (below); **phase closed 2026-11-28 (D538)**, bar 6's reread later. **Reviewed against `flows` 9 on 2026-12-04 (D608):** every flow read goes through `FlowFiles.Load`/`Expand`, keyed on a step's content and place, never its number; status back to done.

Phase 4 tests what a ticket asks. Nothing yet shows what the whole app does and which of it no test checks, and
`spec.md` item 4's "an easy way to quickly denote priority or just invalid" was never built. Phase 5 adds:

1. **"Tested by" on every flow path, check and exit** (D485 (1)), built with the linkage, by code. Said two ways,
   never merged: **runs** (a test passes through the code) and **checks** (the test fails when the path is switched
   off, D492); ❌ when no test reaches it.
2. **Edge cases the code doesn't handle** (D485 (2), D491): an AI proposes, one per kind per flow, each kind gated by a
   code fact, never repeating a handled exit; the PM confirms per kind.
3. **The PM's whole-app view** (D485 (3), D487, D488): `specs/tests/`, one page per code area; the PM ranks each area
   critical, important or not needed, flows inherit and may be overridden; untested security paths always on top.
4. **Gap-filling tests** (D485 (4), D490, D492): written most important first through Phase 4's loop, each passing
   today and failing with its path switched off; integration tests on the repo's own service setup.
5. **The per-change pick** (D485 (5), D486): for any PR, three levels (targeted, related, full suite when code's rules
   say so), blind spots raise the level, the full suite still runs on merge or nightly. Consumed by Phases 6 and 7.

Example (Kavita, Want to Read, D491's worked page): "Only users allowed to see a series can add it" is handled
(`WantToReadController.cs:78`), 🔒, ❌ no test; the area is ranked important, so it sits on top of the area page, and
layer 7 writes a test that passes today and fails with line 78's check switched off.

## Layers

Each layer gets a narrow fresh check (D158) and must pass its D493 bar before the next starts (D494). D138's cut
rule: a part that fails its bar gets one fix attempt.

| # | Layer | Output | Bar (D493) | Cost |
|---|---|---|---|---|
| 1 | "Tested by" in the flows, from coverage (D495) | `stangent tests coverage`, `.stangent/coverage.json`; `testedBy` on each scenario; `flows` v7 | 1: ≥ 95% of claimed reaches real, ≥ 80% of real reaches found, against a coverage run | free |
| 2 | Switch-off check, assert match | `stangent tests check`; `specs/tests/checked.json` | 2: every planted weak test caught, ≤ 5% false | free |
| 3 | PM pages, answers, `/stangent:tests` | `specs/tests/index.md`, `<area>.md`, `answers.yaml` | 6: the owner reads one page per app unaided | free |
| 4 | Per-change pick | `stangent tests pick --base <ref>` | 4: ≥ 95% of broken tests picked, ≤ 50% of the suite | free |
| 5 | Edge-case proposals | `stangent-edge-proposer`, `tests edges-check` | 3: ≥ 50% of past added checks proposed | ~$2–4 |
| 6 | Switch widened (6a), then AI "written for it" (6b) | 6a: `tests check` switches change lines and rethrows (D526); 6b: `stangent tests read`/`read-check`, `stangent-check-reader` for what's left (D528) | 6a: as bar 2; 6b: sampled, as D416 (D523) | 6a free; 6b ~$2–3.5 |
| 7 | Gap-filling tests | `stangent tests fill`: the test writer on `fix start`'s branch, D490 (1)'s service setup | 5: ≥ 80% of 16 paths get a test passing today and failing switched off; no test changed (D525) | ~$2–6 |

### Layer 1: "tested by"

- **What reaches what:** a test reaches a point when the graph's lines lead from the test method to it (the same
  backward walk `graph impact`'s "tests that cover it" and D480's `TestedHere` use, through calls and the endpoint
  hop). A path's own point: the exit's point for an early exit; for the main path, the flow's start point and every
  backend action its HTTP steps run.
- **Written into the flow files:** each scenario gains `testedBy`: test ids (the graph's), capped, with a count; the
  Markdown's Scenarios list says "runs: N tests" or "no test reaches it". `flows` v6 → v7 (additive); its readers
  (r4, tm, Phase 5) go `needs review` until checked (D20).
- **Bar 1's harness** (`benchmark/tests-map/`): on Sonarr and Kavita, a sample of (path, test) pairs the graph claims,
  each test run alone with line coverage, the exit's line looked up in the result (precision); and a sample of tests run
  alone with coverage, every exit line they executed checked against the graph's claims (recall). Sample sizes and seeds
  committed before the run.
- **If bar 1 fails:** the fix attempt takes "tested by" from per-test coverage recorded by a full run, the graph only for
  code added since.

### Layer 2: switch-off check

For a (path, test) pair: copy the repo to a scratch worktree, rewrite the exit's condition so the exit is never taken
(or always, for a path that needs it), build, run the test, put nothing back into the real checkout. "Checks" when the
test fails switched off and passes as is. First the free assert match (D489 (1)): an exit's own exception type, status
code or message in the test's asserts marks it before any run. Only critical and important areas, capped per run.
Bar 2's harness plants weak tests (an existing checking test with its asserts removed).

### Layer 3: the PM pages

`stangent tests map` writes `specs/tests/index.md` and one page per area (D488, D491): the untested security list,
edge cases by kind with the handled ones, then each flow's behaviours with ✅ checks / 🟡 runs / ❌ none and its spec
sentence and ruling where the truth map links one; technical exits from one input grouped into one line.
`specs/tests/answers.yaml` holds area calls, flow overrides and edge-case answers, who and when from git; `tests map`
checks every value. `/stangent:tests` takes answers by number. The spec view's index gains one line linking here.

### Layer 4: the per-change pick

Built as D519 (`docs/tests.md`, "tests pick"): level 1 from coverage (D495 made the graph's test reach the wrong source),
level 2 the classes that ran the direct callers, the graph's impact walk only where coverage can't speak. The design
below is the original; D519 records what changed.

`stangent tests pick --base <ref>`: the changed methods (git diff mapped to graph points), level 1 tests reaching them,
level 2 tests reaching their callers (`graph impact`), level 3 the full suite when a rule fires (a hub, an access check,
a migration or schema file, startup or configuration, a package version), naming the rule; a 🟡/❓ line on the change
raises the level. Output: contract `test-pick` v1. Bar 4 replays past commits whose full run broke a test.

### Layer 5: edge cases and business words (moved before layer 4, D507)

Built as D508 (`stangent tests words`, `docs/tests.md`): per behaviour code picks what it does, who, its handled cases and guards,
and gates six edge-case kinds (E1–E6) open, handled or impossible on code facts; one paid writer words them and proposes at most
one case per open kind, checked by code. The PM's page per area leads with the behaviours; a developer page sits beside it. Bar 6's
retry reads Kavita's Want to Read and Sonarr's Series › Add New.

### Layers 6–7 (planned 2026-11-27, D522–D525; agreed by the owner)

What's left after layers 1–5, counted from the benchmark clones' developer pages (a shared check counted once per flow):
🟡 is almost all main paths (Sonarr 400 of 550, Kavita 144 of 146; Sonarr's 💼 236 and 🖥 164, Kavita's 93 and 51), and a
main path is 🟡 when a class ran any line of the flow's steps (Sonarr's Add a series: 43 classes, file-name builders among
them). ❌ is the big pile: Sonarr 3,058 exits and 324 main paths, Kavita 1,987 and 141; Kavita has no controller tests.

#### Layer 6: what proves a test checks a path the switch-off check can't reach (D522, D523)

**6a, the switch widened, by code, free (owner, D522: "Code first, AI rest").** Two more ways (a third, `catch` exits, dropped while building, D526: a disabled catch lets the error escape and fails every test passing through) to switch a path off, run by
`stangent tests check` with D497–D499's machinery (scratch worktree, the class as is first, `checks` = passes as is, fails
switched):

| Path | Switched off by | Example |
|---|---|---|
| a main path of a flow that changes something (💼) | each change step code already picks (D508's B: a save, delete, file write, queue, push, outside call) whose line is a statement on its own (a call whose result isn't used, `await` allowed) is wrapped never to run: `if (!object.ReferenceEquals(null, null)) { <statement> }` | Sonarr `_seriesRepository.Insert(series);` skipped; a class whose `Verify(... Insert ...)` or read-back fails checks it |
| a bare `throw;` in `catch (T name)` | it becomes `throw new global::System.InvalidProgramException("stangent: switched off", name);` (D498's wrapper) | Sonarr's 18 `cant-switch-off` rethrows on the clones |

- **Which classes run:** only those coverage saw run the switched line (not every class that ran a line of the flow): 43 for
  Add a series becomes the few that ran the `Insert` line.
- **A main path with several changes** is ✅ only when every change step is checked, else 🟡 "checks 1 of 2 changes" (D506 (8)'s
  weakest way). A change whose result is used (`var id = Insert(x);`), inside a lambda or expression body, or written more
  than once on its line stays `cant-switch-off`, with why, for 6b.
- **Bar 6a (frozen before the run, free, as bar 2 and on Sonarr only, since planting is repo-specific, D504 (3)):** on the
  pairs 6a finds `checks`, a planted copy of the class with every assert line removed (D503's planting) comes out `runs-only`
  every time; of the pairs whose test file verifies or asserts the change's own method by name (Moq `Verify(` naming it), at
  most 5% come out `runs-only`. Sample and seed committed first. One fix attempt (D138).

**6b, the AI reads what's left, paid (D489 (2), narrowed).** For the 🟡 paths with no code verdict after 6a
(`cant-switch-off`, `catch` exits among them, D526; `doesnt-compile`; a read-only flow's main path), in areas ranked critical or important (D487) or named
with `--area`:

- **Pairs:** for an exit, the classes coverage saw run its line; for a main path, the classes that ran the server handler's
  own return or last line; at most 5 per path (those whose test files name the handler's method first). A pair with a code
  verdict (`checks`, `runs-only`) is never sent: code wins (D18).
- **The reader** (`stangent-check-reader`, Sonnet 5.5 medium pinned, Read, Grep, Glob inside the repo, the read-only hook,
  one call per area, 30 turns, `--max-cost`): per pair, `checks` with the test method and its assert line quoted, or
  `doesnt` with one plain reason.
- **Code checks:** the quoted line exists in a test method of that class (the graph's test case and its lines), it is an
  assert (an `Assert`, `Should`, `Verify`, `Expect` or the repo's own assert helper the line calls), and the class runs the
  path (coverage); one retry; a failing answer stays 🟡 and is counted (D111).
- **Stored and shown:** verdicts `read-checks` / `read-doesnt` in `specs/tests/checked.json` with the quote and D499's
  fingerprint, reused until it changes. The PM page shows ✅ with "a test was read to check it, not seen failing"; the
  developer page shows the quote. `test-map` v1 → v2 (two verdict values and a `quote` field); `flows build` and `tests map`
  read both.
- **Bar 6b (frozen before the paid run, as D416):** on Sonarr and Kavita, in the two areas per app with the most 6b pairs
  after 6a's run (picked by code, the list and its hash committed first), every kept `read-checks` up to 50 per app (fixed
  seed beyond that) and 20 `read-doesnt` per app, judged by a fresh read-only agent against the test and the path (D61):
  at least 95% of `read-checks` right (an overclaim turns ❌ into ✅), at least 80% of `read-doesnt` right (an underclaim
  only leaves 🟡). One fix attempt (D138).
- **Cost:** my estimate $0.20–0.60 per area on Sonnet, four areas about $1–2.5 plus the judge about $1; asked before it
  runs.
- **As built (D528):** a read-only main path's verdict sits on its server handler's first line; only `cant-switch-off` /
  `doesnt-compile` pairs go (a 🟡 exit with no verdict is counted, `tests check` first); a read verdict replaces the pair's earlier
  one and `tests check` keeps it until code reaches `checks` or `runs-only` there; one call per area, one retry per area; a failing pair stores
  nothing and goes again next run; shown through `testedBy.read` after `flows build` (`docs/tests.md`, "tests read").

#### Layer 7: gap-filling tests (D524, D525)

`stangent tests fill --map <id> [--area <n>]… [--max N] --max-cost <usd>` and `plugin/scripts/tests-fill-run.sh`.

- **Not the fixer (my call, within D485 (4)):** the fixer changes app code; a gap test must change none. Layer 7 takes the
  loop's other parts: `fix start`'s branch and worktree (`stangent/tests-<area>`, `.stangent/tests-fill/<area>/worktree`,
  its `dirty_base` refusal), the test writer, code's checks with one retry, a person's approval, nothing pushed (D347).
- **Which paths:** ❌ paths, then 🟡 paths with a `runs-only` or `read-doesnt` verdict, in areas ranked critical or important
  (or `--area`), **only where code can switch the path off** (D497–D499 and 6a). A test that can't be seen failing proves
  nothing (D492 (2)), so the rest are listed "no test written: nothing code can switch off to prove it", never written.
  D518's role-rule paths (an attribute, ⚪) are among them: no unit test reaches an attribute, and Kavita has no HTTP-level
  harness.
- **Order, most important first:** critical areas before important; within an area the 🔒 list first, then each flow's own
  main path, its own exits, then shared checks (a place in 10+ flows, written once for the app) last; a grouped "N ways" line
  gets its first way before any line gets a second. At most `--max` paths per area per run (default 8).
- **The writer:** `stangent-test-writer` in a gap mode (Sonnet 5.5 medium, D348's caps): per path its words (layer 5's line
  where worded, else the code's label), its file, line, condition and outcome, the classes that run it today as the nearest
  tests to follow (D480's "How this code is tested here"), the repo's test levels and committed skills (D430), and the
  service setting. One test per path (data rows allowed), at the lowest level that shows it (D426 (2)): Kavita's
  `WantToReadController.cs:78` by calling the controller with a user who can't see the series, on the SQLite unit of work
  its service tests already use.
- **Code checks, in order:** the schema; each test names one listed path; its file is one a test target runs; no existing
  test or file changed (D447, the feature writer's check); no mock in an integration file (D426 (1)); the test passes three
  runs on today's code (as D477's guards); the class holding it, run with its path switched off (layer 2's switch, that one
  class), fails, and the failing test is the new one. One retry with the failures; a test failing again is dropped and counted,
  the others kept.
- **A person:** kept tests are committed on the area's branch (`test: fill <area> (<n> paths)`) and their `checks` verdicts
  written to `checked.json`; the developer reads each in `/stangent:tests` (the test, its path, "passes today, fails when line
  78's check is switched off") and merges the branch in their own pull request.
- **Services (D490, owner D524: "Wait, put on roadmap"):** only D490 (1): code finds how the repo already starts what its tests
  need (a compose file, an Aspire AppHost, a test base class starting a container or the app, Sonarr's `NzbDroneRunner`),
  `stangent.yaml` `tests.services`, confirmed once by a developer (D73). Sonarr and Kavita need none (SQLite). D490 (2), the
  drafted setup and testing skill, waits for the first app that needs services (`roadmap.md`).
- **Bar 5 (D493 (5), sample frozen now, D525):** Kavita area 7 Want To Read and Sonarr area 2 Series › Add New (layer 5's two
  areas, already worded), by `--area`, up to 8 paths each in the order above; the list and its hash committed before the run.
  Of the paths sent, at least 80% end with a kept test (passes today, fails switched off, within the one retry); a path the
  writer gives up on counts as a miss; no existing test changed in any. One fix attempt (D138).
- **Cost:** my estimate $1–3 per area on Sonnet (D493 said $3–6 for both), `--max-cost 4` per area; asked before it runs.
- **As built (D535):** kept verdicts are committed on the area's branch with the tests; "fails switched off" is the new test run
  alone failing (an assert or an error, as layer 2); one call per area, 80 turns, capped at what's left rounded down; unit and
  integration only; `tests.services` added, the base-class source not built; branch by the area's slug; a test failing twice is
  dropped with its file (`docs/tests.md`, "tests fill").

**Order of work:** 6a (free) and its bar → 6b's reader and code checks with fakes → narrow fresh check (D158) → 6b's paid run
and its judge (asked) → layer 7 with fakes → fresh check → bar 5's paid run (asked) → end-of-phase report.

## Contracts

- `flows` v7 (layer 1): `testedBy` on each scenario.
- `test-map` v1 (layers 2–3): `specs/tests/checked.json` and `answers.yaml`; v2 at layer 6b (D523): verdicts `read-checks` and
  `read-doesnt` with a `quote` (read inside Phase 5 only: `flows build`, `tests map`).
- `test-words` v1 (layer 5, D508): `specs/tests/words.json`; `answers.yaml` gains `cases:` (additive).
- `test-pick` v1 (layer 4): the pick's JSON, read by Phases 6 and 7.
- `test-words` v3 (D634): the writer's own cases (`free`, `freeNext`); v4 (D717, D741, D742, 2026-12-14): an entry's short
  `name` and `weighed`, each case's and own case's `weight` (serious or minor) and `weightWhy`; a v2 or v3 file is still read and
  its entries worded again on the next paid run.
- `test-map` v5 (D768, 2026-12-16): `answers.yaml` gains `features:` (`'<feature id>': critical`), the rank of a feature the FSD has no
  section for; a section's rank covers all of its feature. A v4 file reads as before.
- `test-map` v4 (D757, 2026-12-16): `answers.yaml` gains `sections:` (`'<doc> S-0025': critical`), an FSD section's rank, covering
  the behaviours its own sentences link to; read before an area's, after a behaviour's own.
- `test-map` v3 (D742, 2026-12-14): a case line in `answers.yaml` may carry the PM's weight between the answer and the note
  (`'flow:<id> X1': gap minor 'note'`), additive; D715's rule tags on the PM pages are computed, not stored. Read by Phase 6
  (`PrReview` through `TestPages.Load`, priorities only): marked `needs review` (D20).

## End-of-phase report

Written 2026-11-28, after bar 5 (D537). Every layer is built and past its bar or settled by the owner. **Closed 2026-11-28 by
the owner (D538: "close phase 5, ill reread later"):** bar 6's reread (D517) is left open, not a condition of closing.

### 1. What was built

**Layer 1, "tested by" (D495, D496).** `stangent tests coverage` runs each test class once with coverage
(`.stangent/coverage.json`); `flows build` writes `testedBy` (runs, by test class) on every scenario. The graph's own
walk was dropped as the source after bar 1 (Sonarr 0 of 146).

**Layer 2, the switch-off check (D497–D505).** `stangent tests check`: per (path, test class) the exit's condition is
rewritten never to fire, or a `throw` wrapped in another exception type (D498), in a scratch worktree; the class is run
as is and switched off. `checks` = passes as is, fails switched; `runs-only`, `cant-switch-off`, `doesnt-compile`,
`fails-today` otherwise. Verdicts with fingerprints in `specs/tests/checked.json`.

**Layer 3, the PM's pages (D506, D518).** `stangent tests map` writes `specs/tests/index.md` and a page per area: the
untested 🔒 list (including D518's role rules from `[Authorize]`), behaviours with ✅ checks / 🟡 runs / ❌ none, and a
developer page beside it; `answers.yaml` holds area ranks, flow overrides and edge-case answers; `/stangent:tests`
takes answers by number.

**Layer 5, business words and edge cases (D507–D516).** `stangent tests words`: code picks each behaviour's facts and
gates six edge-case kinds (E1–E6); `stangent-case-writer` (Opus, read-only tools) answers each open kind as a case,
handled or none, citing the lines it read; code checks every line, quote and that it lies on the flow's way.

**Layer 4, the per-change pick (D519–D521).** `stangent tests pick --base <ref>`: level 1 the classes coverage saw run
a changed point, level 2 those that ran its direct callers (through interfaces), level 3 the full suite when a rule
fires, naming it. Contract `test-pick` v1.

**Layer 6a, the switch widened (D522, D526, D527, D529).** `tests check` also skips a 💼 main path's change statements
and wraps bare `throw;` rethrows; only the classes that ran that line. `catch` exits were dropped (a disabled catch fails
every test passing through).

**Layer 6b, the AI reads what's left (D528–D534).** `stangent tests read` / `read-check` and `stangent-check-reader`
(Sonnet, read-only): per `cant-switch-off` / `doesnt-compile` pair, `checks` with the assert quoted and `ifBroken`
traced, or `doesnt`; code checks the quote is an assert in that class and the class runs the path. Shown 🟡 "read, not
proven", never ✅ (D534).

**Layer 7, gap tests (D524, D525, D535–D537).** `stangent tests fill` / `fill-check` and
`plugin/scripts/tests-fill-run.sh`: only paths code can switch off, most important first (🔒, main path, own exits,
shared last, 8 per area); `stangent-test-writer` in gap mode on branch `stangent/tests-<area>` in a worktree; code keeps
a test only if it names one listed path, sits in a file a target runs, changes no existing test or file (D447), has no
mock in an integration file, passes 3 runs today and fails with its path switched off; one retry; kept tests committed
with their `checks` verdicts; nothing pushed. Paths code can't switch off are listed "no test written". `stangent.yaml`
`tests.services` (D490 (1)) added.

**Contracts provided:** `test-map` v2 (v1 at layers 2–3; v2 at 6b adds `read-checks` / `read-doesnt` and `quote`, read
only inside Phase 5), `test-words` v1, `test-pick` v1. **Changed:** `flows` v6 → v7 (`testedBy`, additive). **The
benchmark:** `benchmark/tests-map/` (bars 1, 2, 6a, 6b and 5's harness and frozen lists), `benchmark/tests-pick/` (bar 4).

### 2. Benchmark results

Measured on Sonarr and Kavita, two of D6's six. First report for this phase.

| Bar | Measure | Result |
|---|---|---|
| 1, "tested by" (D493 (1)) | ≥ 95% of claimed reaches real, ≥ 80% of real found | graph: **failed**, 0 of 146 (D495); coverage fix: precision 95/95 (Sonarr), 9/9 (Kavita); recall 3/3, mostly unmeasurable (D496): **accepted** |
| 2, switch-off (D493 (2)) | every planted weak test caught, ≤ 5% false | 29/30 (D500), the fix worse (D501); the miss was the harness's planting (D502, D503); **met**: planted 39/39, false 2/63, 3.2% (D504) |
| 6, the owner reads a page per app | unaided | first read **not met** (D507); after layer 5, D512's frozen check **met**: 62/66 lines true (93.9%), 2/2 proposals valid (D516); **the owner's reread still open** (D517) |
| 3, edge cases (D493 (3)) | ≥ 50% of past added checks proposed | **not run**: D507 and D512 replaced it with bar 6's line-level check above |
| 4, the pick (D493 (4)) | ≥ 95% of broken tests picked, ≤ 50% of the suite | **met**: Sonarr 32/32 at a mean 7.4% (8.2% after D521), Kavita 2/2 (both full suite, for named rules) (D520, D521) |
| 6a, the switch widened | as bar 2 | planted 27/27; false 4/27 by the frozen key, all a test verifying another event; with the event type in the key 0/20: **met** (owner, D527) |
| 6b, the reader (D523) | ≥ 95% of `read-checks` right, ≥ 80% of `read-doesnt` | `read-doesnt` 19/19, then 20/20; `read-checks` 25/28 (89.3%, D531), after the one fix 25/27 (92.6%, D533): **not met**; owner: shown 🟡 "read, not proven" (D534) |
| 5, gap tests (D525) | ≥ 80% of 16 paths kept, no test changed | **met**: 14/16 (Kavita 6/8, Sonarr 8/8), 0 dropped, no existing test or file changed (D537) |

**Paid spend recorded:** about $3.80 for the AI steps (layer 5 $0.85 across D509, D511, D515; 6b $1.98; layer 7 $0.93),
plus fresh checks and judges in tokens. The suite: 2235 of 2235 (2026-11-27, layer 7's commit).

### 3. Decisions made or changed

Grilled D485–D494; built and measured D495–D537. Changed on the way: the graph lost "tested by" to coverage (D495);
bar 2's planting was the harness's fault, not the switch's (D502, D503); the PM page was rebuilt around business
behaviours, layer 5 before layer 4 (D507), and the case writer reads the code (D512), which retired bar 3's form;
🔒 reads `[Authorize]` (D518); layer 6 code first, AI for the rest (D522), `catch` exits dropped (D526); 6b's reader
kept but its verdicts shown 🟡, never ✅ (D534); D490 (2), the drafted service setup, waits for an app that needs one
(D524). Full entries: `decisions.md`, D485–D537.

### 4. Known gaps

- **Bar 6's reread** is the owner's (`benchmark/results/2026-11-26-tests-map/pages-d512/`, D517).
- **Bar 3 as frozen was never run.** Edge cases are measured only by D516's line check on two areas (2 proposals); how
  many real past checks they would have proposed is unknown.
- **6b's reader overclaims** about 7% of `checks` (asserts that hold whatever the path does: same-setup values, a mock
  returning what it was given); shown 🟡 for that reason.
- **Most paths have no test and many can't get one by layer 7:** Sonarr 3,058 ❌ exits, Kavita 1,987 (counted before
  layers 6–7); paths code can't switch off (role attributes, `catch` exits, a change whose result is used) get "no test
  written".
- **Gap tests prove a line is relied on, not that data lands:** bar 5's tests are unit tests with mocks; no person has
  read them yet (D537); one non-compiling test sinks its project's others on an attempt (D535 (10)).
- **Recall of "tested by"** is near-circular at class grain (D496); ⚪ role rules are not measured by coverage (D518).
- **The cost guard's rounding** (`Math.Round(cap − spent, 4)` in other drivers) can stop a run early (D531); layer 7
  rounds down to the cent and avoids it.
- **Blind spots:** two apps, both C# with SQLite tests and no services; Sonnet 5.5 and Opus at medium effort; bars on
  two to four areas per app.

### 5. Impact on other phases

`flows` v7 (additive `testedBy`): r4 and tm still consume v1 and v6 and stay `needs review` (D20); their readers ignore
the new field. `test-map` v2 and `test-words` v1 are read only inside Phase 5. `test-pick` v1 is for Phases 6 and 7,
neither built. Phase 5 consumes current versions of every contract it names (`phases check`: no stale entries).

### 6. Follow-ups

- **The owner:** bar 6's reread (D517), later (D538); what it finds reopens the pages, not the phase's other layers.
- **Phase 6 (PR):** show the senior `tests pick`'s levels and what wasn't run; flag untested critical behaviours a
  change touches (D486).
- **Phase 7 (deploy):** run the pick's levels, the full suite on merge or nightly.
- **Roadmap:** D490 (2), a drafted service setup and testing skill, for the first app that needs services (D524).
- **Ideas (improvements.md §7):** layer 7 skipping a throw no input can reach (D537).
- **When asked, paid:** bar 3 in its frozen form; layer 7 on more areas, with a developer reading the kept tests.
