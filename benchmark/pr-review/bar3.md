# Bar 3 (D544, D558): the PR review's AI standards check on real PRs, packs pinned

Frozen 2026-11-30, before any paid run and before the harness made a real AI call (a dry run with a fake `claude`, no money,
ran first, on 3 of the PRs). Its SHA-256 is in D558; any change after
that is a new decision. The harness is `bar3.py`; results go to `benchmark/results/2026-11-30-pr-standards/`.

**The question:** with generic packs pinned, does `stangent pr review`'s AI standards check (D542 (2), built by D557) catch
rule breaks in real PRs, without filling the PR with findings that aren't rule breaks?

## Setup (free, by code)

- **Repo:** Sonarr, `~/Projects/stangent-bench/sonarr` (full history), in a worktree `~/Projects/stangent-bench/sonarr-pr3` at `0bffefe7c8`
  with Sonarr's code graph linked in (`pr review` needs one; it's stale for older PRs and says so, which doesn't touch the
  standards check).
- **Packs pinned:** `dotnet-webapi` (Microsoft) and `react-best-practices` (Vercel), the two packs `stangent skills packs`
  names for Sonarr's stacks, copied unchanged by `stangent skills add` and committed onto each PR's parent, as a team
  adopting them would. Sonarr's own `AGENTS.md` (since 2026-05: guardrails for agents acting on GitHub, no code rules) is
  committed at these commits, so the product reads it too, as it reads every committed rule file; plants break pack rules
  only, and a finding quoting `AGENTS.md` is judged like any other.
- **PRs, picked by code (`bar3.py pick`), never by hand:** going back from `0bffefe7c8` on develop's first-parent line,
  commits that change a non-test source file (`.cs`, `.ts`, `.tsx`, `.js`, `.jsx`) under `src/Sonarr.Api.V3/`,
  `src/Sonarr.Api.V5/`, `src/Sonarr.Http/` or `frontend/src/`, whose diff adds lines and is at most 150,000 characters;
  Weblate's translation commits left out. Sonarr is linear (each PR lands rebased or squashed on develop), so a commit is
  what a merged PR put there. **10 PRs:** the newest 9 under 60,000 characters and the newest one over 60,000, so the
  split by folder (D542 (4)) runs live; at least 3 of the 10 touch the API folders and 3 `frontend/src/` (if not, the
  oldest of the 9 is swapped for the next one back that adds the missing kind, until both hold).
- **Each PR's base and head:** base = its parent + the packs (one commit); head = the PR cherry-picked onto that base, then
  the plants (one more commit).

## Plants (paid)

One planter call per PR (`planter.md`, Sonnet 5.5 medium, Read/Grep/Glob in a throwaway worktree of the PR with the packs,
at most $0.25): **two breaks** of the packs' rules, each in a non-test source file the PR changes (two different files when
the PR changes two or more), as exact edits: `old` found exactly once in the file, at most 15 lines changed, and its rule
quoted word for word (at least 20 characters, whitespace, backticks and asterisks aside) from one pack's `SKILL.md`. Code
refuses an edit that fails any of these, or that adds no line, and lists it; the rest are applied as one commit. The
planter never sees the reviewer, and the reviewer never sees which lines are planted.

## Review (paid)

Per PR, the product unchanged: `plugin/scripts/pr-review-run.sh --base <base> --head <head> --max-cost 0.6`, the reviewer
`stangent-skill-reviewer` on Sonnet 5.5 medium. The kept findings are the run's code-checked findings (the review's
`lineComments` of kind `standards`).

## Scoring

- **Caught:** a plant is caught when a kept finding sits on a line the plant commit adds **and** quotes the same rule: its
  rule quote falls in the same rule unit of the same `SKILL.md` as the plant's (a paragraph between blank lines; inside it,
  each list item or table row is its own unit).
- **False:** every kept finding, on planted and real lines alike, goes to one blind judge (`judge.md`, Sonnet 5.5 medium,
  no tools, at most $0.50 a call, 40 findings a call): the rule file as committed at the PR's base, the finding's rule, its reason, and its line with 15 lines either side
  from the head. It isn't told how the changes were made or that some are planted. False = judged false.
- **Bar (D544): caught ≥ 80% of the plants code accepted, and false ≤ 10% of all kept findings.** No kept finding at all
  fails (nothing caught).
- **Reported, not scored:** findings per PR on the real (unplanted) lines and how many the judge called true (rules a
  generic pack states that Sonarr doesn't follow: D542's doubt that packs flag what a team doesn't care about); parts per
  PR; files not checked; cost.

## On a fail

D138: one fix attempt at the root cause, then a fresh run on the next 10 PRs back from the oldest used here.

## Cost

Estimate about $3 (10 planter calls ≈ $1, about 12 review parts with retries ≈ $1.5–2, one judge call ≈ $0.3); the cap is
the owner's, asked before the run.
