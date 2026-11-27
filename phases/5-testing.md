---
phase: 5
name: testing
status: in progress
consumes: { store: 1, cli-conventions: 4, code-graph: 7, flows: 7, rulings: 2, truth-map: 3, ticket-bundle: 3 }
provides: { test-map: 1, test-pick: 1 }
---

# Phase 5: the app as a whole, and the tests each change needs

**Grilled 2026-11-26 (D485–D494).** Status: layer 1 built 2026-11-26 (`9d04cf2`: `TestedBy`, test cases only, `flows` v7 / file version 6); bar 1 failed on the graph (D495: Sonarr 0 of 146); **the coverage fix passed where measurable** (D496: precision 95/95 and 9/9). Layer 2 built (D497–D499); bar 2 failed by one planted test (D500), the fix attempt worse (D501); the rethink (D502) traced the miss to the harness's planting; on the fixed planting **bar 2 passed** (D504: planted 39/39, false 2/63). Layer 3 built and fresh-checked (D506); bar 6's first read not met: D507 reorders; layer 5 with business wording built (D508), free parts tested; the paid retry met its bar (D516); D518 marks role rules 🔒 from the graph; layers 3 and 5 committed. **Layer 4 built (D519) and past bar 4 (D520, D521):** `stangent tests pick`, level 1 from coverage; Sonarr 32/32 broken tests picked at 8.2% of the suite, Kavita 2/2. Next: layers 6–7, planned in detail first.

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
| 6 | AI "written for it" | for paths the switch-off check can't reach | sampled, as D416 | < $1 |
| 7 | Gap-filling tests | through `fix start`, D490's service setup | 5: ≥ 80% pass today and fail switched off; no test changed | ~$3–6 |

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

### Layers 6–7

Planned in detail when layer 4 has passed: their shapes are D489 (2) (the AI step) and D490, D492 (gap-filling). Each paid run
is stated with its cost before it starts.

## Contracts

- `flows` v7 (layer 1): `testedBy` on each scenario.
- `test-map` v1 (layers 2–3): `specs/tests/checked.json` and `answers.yaml`.
- `test-words` v1 (layer 5, D508): `specs/tests/words.json`; `answers.yaml` gains `cases:` (additive).
- `test-pick` v1 (layer 4): the pick's JSON, read by Phases 6 and 7.
