# Layer 5's side-by-side (D320, D421)

Does an agent answering a bug report against the FSD do better, or spend fewer tokens, when it also has layer 5's
review? The design and the bar are D421 (`decisions/6-overhaul.md`), frozen 2026-11-19, before anything ran. This
folder holds the runner, its prompts and one folder per app.

- `gate.py` runs every step (its docstring has the commands). `prompts/` holds what each agent is told. `test_gate.py`
  tests the whole chain with `fake_claude.py`, at no cost: `python3 benchmark/fsd-gate/test_gate.py`.
- `sonarr/public/fsd.md` is the planted Sonarr FSD exactly as the review read it. It comes from
  `stangent fsd export sonarr-fsd --whole` at the clone's `565c192`, source `1e5ebf4d…`, which is the review's
  `fsdVersion`.
- `sonarr/sealed/` is written by the key steps. **Never open it.** It is read only by the grader, by `gate.py`'s own
  code and by the scorer. `gate.py` prints counts and ticket keys only.

## Steps (Sonarr). Each paid step is asked for first, with its cap.

Set `C=~/Projects/stangent-bench/sonarr`, `K=565c19204c0e6ea8c71aa2ae767bd8912e405b6a`, `A=benchmark/fsd-gate/sonarr` and
`G="python3 -I benchmark/fsd-gate/gate.py"`. **One cap covers the whole app's run.** Every paid call is appended to
`$A/ledger.json`, and a call starts only if its whole per-call cap is still left under `STANGENT_MAX_COST`. Use
`STANGENT_MAX_COST=18` for every command. If a command stops on the cap or on a usage limit, run it again: nothing is
lost.

| # | Step | Command | Paid |
|---|---|---|---|
| 0 | Permissions smoke test: one Haiku call must write into `_out/` and be refused a write outside it and any read, grep or glob of a denied folder. It also reports whether user-level instructions load | `$G smoke $C $K $A` | cents |
| 1 | Writer (Opus 5.5, high, $7 per call): exactly 4 of each verdict, or code refuses | `$G key write $C $K $A` | $3–6 |
| 2 | Checker (Opus 5.5, high, $3.5): every report, plus the chapter spread | `$G key check $C $K $A` | $1.5–3 |
| 3 | Only if the check marks a report not ok: one fix round. The writer fixes or drops what was marked, and code prints which reports changed. Then exactly those are checked again | `$G key fix $C $K $A`, then `$G key check $C $K $A --only <the printed keys>` | ~$1–3 |
| 4 | Seal, done by code: drops what the re-check still marks, refuses any report no check passed as it now stands, hashes the set and the prompts into `sealed/SHA256SUMS`, and refuses every later key step | `$G key seal $A` | free |
| 5 | **Commit `sonarr/` (public, sealed, ledger) before any side runs**, with the owner's OK. `sides` refuses an uncommitted or changed set | git | free |
| 6 | Both sides (Sonnet 5.5, medium, $1 and 40 turns per ticket). Resumes, and refuses a resume against another review, commit or FSD | `$G sides $C $K $A benchmark/results/2026-11-18-fsd-review-live/J-sonarr/review.md <out>` | $2–6 |
| 7 | Grader (Opus 5.5, high, $3; X and Y shuffled, seed 421). Runs once: a failed grade is saved as `grades-failed.json` | `$G grade $C $K $A <out>` | $1–2 |
| 8 | Score against D421 (5)'s bar. A run with no answer gets no marks, but its tokens still count | `$G score $A <out> --build-tokens 892619` | free |

`<out>` is `benchmark/results/<date>-fsd-gate-sonarr/`. 892,619 is the review's own token count, from `review.md`'s
header. The whole Sonarr run comes to about $8–17. Kavita repeats steps 0–8 in `kavita/` only if Sonarr passes.

## What every agent call gets

- **The code:** `git archive` of the commit, with `specs/`, `.stangent/` and `stangent.yaml` removed.
- **Its inputs:** placed under `_gate/` in that export.
- **Tools:** read-only (Read, Grep, Glob). The key steps also get Write, allowed only into `_out/`.
- **Folders it can't read:** the stangent repo, the bench clones, `~/Projects`, `~/.claude` and the session scratchpad.
- **Isolation check afterwards:** every path the agent's tools touched must be inside its export, absolute Glob
  patterns included. `gate.py` refuses an export folder (`WORK`, the system temp folder by default) placed under a
  denied folder. Before the first export it removes any `fsd-gate-*` export a killed run left behind there, because a
  checker's export holds the key.
- **Failures:** a call that fails before doing any work (an API, auth or network error) is not saved, and the same
  command retries it. A run that worked and then hit its turn or dollar cap is kept as it ended.
- **What differs between the sides:** side B has `_gate/review.md` and a two-line note about it (`prompts/side-b.md`).
  Nothing else.

## Known leans, reported with the result

- **Bug tickets:** a `bug` ticket is a place where the FSD and the code differ. Those differences are what the review
  is for, and the planted FSD's differences are the ones the review found (29 of 30). The writer never sees the review
  or the planted key, but it may still find the same differences. `works-as-specified` tickets get little help from
  Sonarr's review, which has no matches.
- **Blindness:** an answer that mentions a review reveals its side to the grader. The side prompt asks both sides not
  to say how they found things, and `grade` counts any answer naming a review.
- **Misled tickets:** "misled" is listed by code as a candidate only: B lost points that A got, and B had read the
  review, either opening the file or getting it back from a search. Each candidate is read by hand.
- **User-level instructions:** `--setting-sources ""` may still load `~/.claude/CLAUDE.md`. If it does, both sides get
  the same text, so the comparison stays fair. The smoke step reports it, and the result notes it.
