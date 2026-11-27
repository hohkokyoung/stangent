# Fresh check of the D512 test pages (D61, D158): brief

You are a separate checker with a fresh context. Read only; change nothing anywhere. Judge whether the PM's test pages tell
the truth about the code. Don't trust the pages, the developer pages or any reasons in them: check each claim in the source.

## What to read

Two areas, each a PM page, a developer page and `words.json` (the AI's words and answers, already checked by code for format,
quotes and line numbers only, not for truth):

- Kavita, area 7 Want to Read: repo `~/stangent-bench/kavita-testmap`, pages `specs/tests/want-to-read.md`,
  `specs/tests/dev/want-to-read.md`, `specs/tests/words.json`. Flow files are linked from the developer page
  (`specs/areas/want-to-read/*.json`).
- Sonarr, area 2 Series › Add New: repo `~/stangent-bench/sonarr-testmap`, pages `specs/tests/series-add-new.md`,
  `specs/tests/dev/series-add-new.md`, `specs/tests/words.json`. Judge behaviours 2.1–2.5 (those with words); skip the rest.

The source code is in each repo. Use Read, Grep and Glob. Don't run anything that writes.

## What to judge

1. **Each worded line on the two PM pages** (only the PM pages): each behaviour's heading, its "Started by", each line under
   "What the app does", each line under "Already handled by the app" (including those marked "found by the writer"), each
   proposed case's text. A line is **true** when the code does what it says, under the conditions it says; **false** when
   the code contradicts it, or it claims something the code doesn't do (a message the user never sees, a condition that
   doesn't hold, a branch that doesn't exist). Count a repeated line once per place it appears.
2. **Each proposal** (a numbered `<area>.<flow> E<kind>` line under "What could go wrong"): **valid** when it is a real risk
   for that behaviour, reachable by a user or by the app's normal running, that the app does not already handle somewhere
   (look for guards anywhere on the way: the client, the handler, what it calls, the database schema, a queue). Invalid when
   it is already handled, can't happen, or isn't this behaviour's risk.
3. **Not in the bar, report them too:** each "Judged no real risk here" kind (its reason is on the developer page under
   "The writer's answers"): is the reason right, or is there a real unhandled risk the writer missed? And each kind the code
   marked `impossible` or `handled` on the developer page ("Edge-case kinds, by code"): right or wrong.

## The bar (frozen, D512 (5))

At least 80% of proposals valid and at least 90% of worded lines true.

## What to return

Write your report to
`benchmark/results/2026-11-26-tests-map/pages-d512/check.md`
(under 1,500 words): the two numbers (lines true of total, proposals valid of total) per area and together, whether the bar
is met, then every false line, invalid proposal, wrong "no risk" reason and wrong code verdict, each with `file:line`
evidence and one sentence why. Then say in your final message the two numbers and the bar verdict.
