# The PR review (Phase 6)

`phases/6-pr.md` holds the plan; D539–D546 the decisions. Layer 1 is built: the review by code. Posting (layer 2) and the
AI standards check (layer 3) are not.

```bash
stangent pr review --base main                    # the working tree against main (untracked files included)
stangent pr review --base main --head HEAD        # two commits
stangent pr review --base main --format md        # the summary comment and the line comments as Markdown
```

The code graph, `.stangent/coverage.json` and the flows should describe the base; the review says which doesn't
(`stale`), and marks its ⚠ list unsure. Free, no AI, nothing posted, never blocks. It points at risk; it never says whether
the code is right.

## What it holds (contract `pr-review` v1)

- **`touches`:** the areas and flows the change lands in. A flow is touched when its start or a step sits inside a changed
  method or runs one (its main path), or an exit's own line or a condition's line is replaced (that exit). A start flow
  continuing into a touched shared flow is touched through it (one hop, as D410).
- **`impact` (D545):** `dependents`, the direct callers outside the change (through an interface or base method that
  dispatches to it, 🟡 and named), ✅ proven or 🟡 guessed (a frontend hook too), each with its area and rank, at most 10 then `more`; unconfirmed (`dependentsNote`: bar 1 (c) 29 of 30, D551); `unsure` (❓), changed
  points the graph may miss callers of; `reach`, everything the impact walk reaches; `values`, where a changed property,
  field or setting's value goes (`graph value`, D458); `rulings`, the PM's truth-map entries whose flow, node, file or
  screen the change touches.
- **`tests` (D540):** the pick as `tests pick` makes it (level, rules, counts, what's left out; shown, never run), then each
  changed path of a ranked flow: ⚠ `warnings` for a **critical** flow's path that is ❌ or runs only; `notes` for 🟡 read
  or not measured; `important` untested paths listed plain; ✅ counted. A shared flow takes the highest rank of the start
  flows continuing into it. With no rankings, `notRanked` says so.
- **`testChanges` (D541, D447 (b)):** in a test file that existed at the base, `assert-changed`, `data-row-changed`
  (`[TestCase]`, `[InlineData]`, `[DataRow]`, `TestCaseData`, object-array rows, `parametrize`, `.each`),
  `expected-changed` (a value an unchanged assert of the same test reads), `assert-deleted`, `test-deleted`, `skipped`
  (`[Ignore]`, `[Explicit]`, `Skip =`, `.skip(`, `xit(`, pytest and unittest skips), and `may-read` (a changed literal
  outside any test method, or a changed data file beside the tests). Spacing alone isn't a change; new tests are never
  flagged.
- **`linters` (D542 (1)):** the fix loop's style check (D431, D429) on the changed files, only reading, only when the files
  on disk are the head's.
- **`standards`:** "not checked by AI" until layer 3.
- **`fixRuns` (D543):** for each `Stangent-Fix: <KEY>` trailer in the range, the fix agent's checks and the second look's
  `not-same` answers from `.stangent/fix/<KEY>/agent-run.json`, or "report not available here".
- **`lineComments`:** each ⚠, test change and linter finding at its `path:line` on the head's side, with a `key` (kind
  and the finding's text, not its line number) so a re-run never posts it twice (D539 (4)).

## Bar 1 (D544, D546)

`benchmark/pr-review/README.md` and `bar1.py`: (a) planted test-expectation changes, 57 of 57 flagged (Sonarr 30, Kavita
27); (b) 20 real Sonarr test-editing commits undone on the base, 9 of 163 flags wrong, 0 of 155 after D548's fixes (Kavita's
history isn't on disk, D547); (c) a fresh check: ⚠ 30 of 30, rulings 5 of 5, dependents 21 of 30, then 29 of 30 after
D549's fix (the miss a TypeScript graph line, fixed at its root by D551). Results in
`benchmark/results/2026-11-29-pr-review/`.
