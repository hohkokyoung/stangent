---
description: Record a PM's calls on the test pages (critical, important, not needed) and answers on edge cases (gap, fine), from plain words, by number (D487, D506, D508); walk a developer through the gap tests `tests fill` wrote (D525).
allowed-tools: Bash(stangent tests answer:*), Bash(stangent tests map:*), Bash(git diff:*), Bash(git log:*), Bash(git show:*), Read
---

The PM reads the test pages: `specs/tests/index.md`, then an area's page beside it. Each area has a number on the index
(`3`), each flow a number on its area's page (`3.7`), and each feature its name or its FSD section's id (`Email`, `S-0025`, in the
index's "By feature", D768). The PM ranks in plain words and never edits `specs/tests/answers.yaml`;
you turn their words into `stangent tests answer` calls, and the command checks each one.

1. Read the map id from the top of the index or any page ("numbered for map `…`") and pass it as `--map <id>` on every
   `tests answer` call, so an answer by an old number is refused. If the PM hasn't given answers yet, say: "Tell me the
   numbers and your calls, for example: Email critical, S-0025 not needed, 3.7 important. A feature's call covers everything in it unless
   you give one behaviour its own."
2. For each answer run one command: `stangent tests answer <n> critical|important|not-needed --map <id>`; to take a call
   back, `stangent tests answer <n> clear --map <id>`. "Not important", "skip", "don't care" mean not-needed only when the PM
   says so plainly; when words could mean two calls, or a number isn't clear, ask before running anything. Never rank
   anything the PM didn't name.
   **A feature:** "Account is critical" or "9.1 critical" said about the FSD: find its id in the index's "By feature" and
   run `stangent tests answer S-0025 critical --map <id>`. One not in the FSD goes by name: `stangent tests answer "feature:Email" critical
   --map <id>` (two of one name: as the index writes it, `"feature:Devices (Settings, under Account)"`). It covers everything the app does in
   that feature, before any area's call; a behaviour's own still wins. An area's call (`3 critical`) is for what has no feature. To word or test that section alone, the paid scripts take `--section S-0025` (D759). `9.1` alone is also a behaviour's number: ask which they mean.
   **Edge cases** are numbered on an area's page like `3.7 E6` (behaviour 3.7, kind E6) and take the same three calls (D774). Critical or
   important: a real problem the app doesn't handle. "3.7 E6 critical: should be once": `stangent tests answer "3.7 E6" critical --note "should be once"
   --map <id>` (the note is what should happen, in the PM's words; leave it out if they gave none). When they only say it is a real problem, or
   "gap", ask: critical or important? "Fine" or "not a problem" is `not-needed`.
   A kind for the whole area, "3 E6 fine": `stangent tests answer "3 E6" not-needed --map <id>` (a behaviour's own answer still wins).
   Cases numbered `X` (`3.7 X1`) are the AI's own, beyond the six kinds (D634): answered the same way on their behaviour,
   `stangent tests answer "3.7 X1" important --note "…" --map <id>`, never for a whole area (each is its own kind).
   `clear` takes one back. Answer only cases the page shows; the command refuses others.
3. After each command, read back `result.summary` in plain words: it names the area or flow, so the PM can tell you if it
   was the wrong one (then `clear` it, or give the right call). If `ok` is false, say what `error.message` says in plain
   words and ask what they meant.
4. When the PM is done, run `stangent tests map` once: it rewrites the pages with their calls. Say how many features are still
   not ranked (`result.featuresRanked` of `result.features`). Remind them: a 🔒 path not checked by a test stays at the top of its area
   page whatever the call, so "not needed" never hides a security gap.
5. Offer to commit `specs/tests/answers.yaml` with the pages under `specs/tests/`. The calls count only once committed, and
   git records the commit's author as who ranked, so commit only when the PM says so.

## Gap tests a developer reads (D525)

When a developer asks about the tests `stangent tests fill` wrote (or `plugin/scripts/tests-fill-run.sh` has run), read each
`.stangent/tests-fill/<area or section>/report.md`. Each kept test sits on that run's branch, `stangent/tests-<area>` or, for an FSD
section (D759), `stangent/tests-<fsd>-<section id>`, committed
as `test: fill <area> (<n> paths)`, with its verdict in that branch's `specs/tests/checked.json`; nothing was pushed.

1. For each kept test say, in plain words: the path (its place and what it does), the test's name and file, and "passes today,
   fails when line N's check is switched off". Show the test's code with `git show <branch>:<file>` when the developer asks.
2. Say what was dropped (failed code's checks twice) or given up by the writer, with why: those paths still have no test, and
   the pages still show them ❌ or 🟡. Paths listed "no test written: nothing code can switch off to prove it" were never sent:
   code can't see a test of them fail, so a test there would prove nothing.
3. The developer approves by merging the branch in their own pull request; never merge, push or open one yourself. After the
   merge, `stangent tests coverage`, `stangent flows build` and `stangent tests map` show the new tests on the pages.
