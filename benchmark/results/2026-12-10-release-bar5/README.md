# Phase 7b bar 5, the paid run (2026-12-10, D647)

`benchmark/releases/bar5.sh` on a fresh local clone of bar 3's fork (main, uat, dev with REL-1 to REL-5), nothing pushed, the
agents on Sonnet 5.5 at medium effort. Bar 3's tickets offer the AI no choice, so the script plants two on dev, each one code
finds itself: REL-6 adds a string extension that REL-7 calls (a dependency finding, "added"), and REL-8 rewords README.md's
first line, which a hotfix (REL-31) changed on main and uat (a conflict). REL-9 is a small change of its own.

**Result: met.** `score_bar5.py` reads each record and checks it again, independently of Stangent's own check:

| Part | Result |
|---|---|
| Every AI sentence kept cites a changed line | 3 before → after sentences and 2 "what each side does", each citing lines the commits add or remove |
| Every recommendation names an offered choice and cites only lines of its commits | 2 of 2: the finding ("add REL-6: a tiny additive helper (3 lines) that REL-7's Greet calls", citing `StringExtensions.cs:23`, `:25`, `Bar5Greeter.cs:9`); the conflict ("keep the branch's version: both only reword README line 1; uat already has the hotfix title", citing `README.md:1`) |
| No release over its cap | each release $0.95, spent $0.04 each |
| The whole run under $2 | $0.08 this run; $0.16 with the first run below |

The person's choices differed from the AI's on purpose (REL-7 held back, not REL-6 added; the ticket's version taken, not the
target's): the records keep both (`decisions[].recommendation`, `conflicts[].recommendation`, `sides`).

**The first run (2026-12-10, $0.08) didn't count:** the fork's releases are cut from main (`release.branches: shared`), but its
hotfix was planted on uat only, so release 2 never stopped; and release 1's other tickets were already on uat. Its one
recommendation and one ticket's words passed the check too. The script now plants the hotfix on main and uat, gives release 1
REL-9, and fails the score unless both a finding and a conflict happened.

**Found:** a reason starting with a capital read "because Both commits…" in the release check: lowered now.

Files: `plan1.json`, `advise*.json` and `.log`, `build*.json`, `conflict2.md` (the stop with the AI's words), `continue2.json`,
`explain*.json` and `.log`, the two records (`2026-12-10-local*.json`, `.md`), `score.json`.
