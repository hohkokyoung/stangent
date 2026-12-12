# D426 (5): features through the loop, measured on real past features

Plan only, written 2026-11-20 with D427. Nothing here has run; the paid run is asked for first (D126), with the cost
below, after the free steps.

## What it answers

1. **Do the acceptance tests capture the feature?** Stangent writes its own tests from the ticket, builds the feature
   until they pass, and then **the developers' own tests, hidden until then, run on Stangent's code**. Stangent's
   tests can pass while testing the wrong thing; the developers' tests can't be fooled that way.
2. **Does slicing pay (D426 (3), gated by D320)?** The same approved tests built two ways: in slices (as built), and as
   one slice with a bigger budget.

## Candidates

A past feature counts when the developers shipped it with tests of their own, it has a ticket's worth of text (an
issue, or failing that the commit's subject), and its tests are new test cases, not test plumbing (several "New:"
commits only touch helpers: those are out). Found with `git log --grep '^New:'` on the Sonarr clone (its history is
complete); the counts are added `[Test]`/`[TestCase]` lines.

| # | Sonarr commit | feature | issue | developers' tests |
|---|---|---|---|---|
| S1 | `1c01b720a5` (2026-10-12) | Fail executables and potentially dangerous files by default for most indexers | #8944 | +2, `IndexerServiceFixture`. **Dropped by the pre-check:** its key fails 1 of 3 on the commit itself here |
| S2 | `599ad86657` (2023-01-13) | Use the file's format title for quality if parsed | #3930 | +2, Core.Test media files |
| S3 | `1b90fbcf7d` (2022-12-05) | IPv6 support for connections, indexers, download clients | #4149 | +1, `HttpUriFixture` |
| S4 | `88f4016fe0` (2024-11-06) | Parse "original" from the release name when specified | #5805 | +3, `LanguageParserFixture` |
| S5 | `acebe87dba` (2025-01-08) | Parse releases with year and season number in brackets | #7559 | +4, season and single-episode parser fixtures |
| S6 | `ba88185dea` (2024-05-03) | Treat batch releases with a total episode count as a full season | #6757 | +2, `SeasonParserFixture` |
| S7 | `0321368cc3` (2023-03-23) | Better path validation for paths from other operating systems | none (subject only) | +1, `PathExtensionFixture` |
| S8 | `b135e5a2a4` (2026-03-02) | Replace HTML-encoded values in release titles | none (subject only) | +1, `BasicRssParserFixture` |
| K1 | Kavita `a9a1ec02ca` (2022-05-25) | Parse Chinese volume and chapter keywords | #1275 | +5, `MangaParserTests` |
| S9 (spare) | `6421bb6218` (2026-08-31) | Parse a WEB release with EAC3 audio as WEB-DL | #8923 | +1, `QualityParserFixture` |
| S10 (spare) | `900cc21d3b` (2026-08-29) | Support for Polish tracker releases | #8908 | +4, parser fixtures |

Added 2026-11-20 by the harness build (D449): K1 is Kavita's only commit that adds `API.Tests` cases for one feature with
a linked issue (its other test-adding commits are bug-fix bundles or have no issue). Spares S9–S13 (`candidates.tsv`)
are recent Sonarr `New:` commits with an issue and a small change, taken in order only while fewer than ten pass.

**Kavita:** the benchmark clone holds 7 commits, so its history must be fetched first (`git fetch --unshallow`, free,
into a separate clone). The same filter then picks 2–4 features with new `API.Tests` cases and an issue; Kavita's
`API.Tests` goes in `fix.integrationProjects`. If fewer qualify, Sonarr's spares fill the ten.

**Said plainly:** every Sonarr candidate is shown by unit tests (parser rules, small services). Integration and
browser levels get little or no exercise unless Kavita supplies some; the run measures the loop and the hidden-key
check, not the level choice.

## Setup, per feature (free, code only)

1. **A sealed checkout.** `git archive <commit>^` unpacked into a new folder and committed there as one commit, in a
   fresh clone area (`~/Projects/stangent-bench/features/<id>/`), never in the benchmark clones (they hold local changes). The
   feature's commit isn't in that history at all, so no agent can find the answer in git.
2. **The key.** The commit's diff of its test files, saved as `benchmark/features/sealed/<id>.patch` outside every
   checkout, its SHA-256 written into `benchmark/features/sealed/manifest.json` and committed before the run (as D421's
   key was sealed). No agent's limits reach it: the test writer, the approver stand-in and the fixer read only inside
   their checkout.
3. **The ticket.** The issue's title and body, fetched once from GitHub and saved as a replay fixture (`tickets.replay`),
   type Story; with no issue, the commit's subject alone. Never the commit body (it describes the implementation).
4. **Checked before anything is paid:** the parent builds; the key, applied to the parent, fails; applied to the commit,
   passes. A candidate failing any of these is dropped and listed.

## The run, per feature (paid)

1. `feature-run.sh --tests`: the test writer (cap $1, 30 turns).
2. **The approver stand-in:** a fresh Sonnet agent with the ticket and Stangent's tests, not the key, answers keep or
   change per test; at most one round of changes (test-only, as the planted truth-map rulings were; it counts toward
   no bar of its own).
3. `stangent feature approve`, `feature slices`, then two arms from the same approved tests:
   - **A, slices:** `fix-run.sh --feature` as built (each slice $3, each call $1 and 30 turns, one retry).
   - **B, one agent:** every approved test in one slice, the call's cap doubled ($2, 60 turns), one retry.
4. The FSD step is left out: these repos have no FSD for the features (D423).

## Scoring (code)

- **Green:** the arm stopped `fixed` (its approved tests pass, checks 1–5 pass).
- **Right by the key:** the key patch applied on the arm's branch and its tests run: every key test passes.
- **Wrong tests:** green but not right by the key (Stangent's tests passed while the developers' failed).
- **Tokens and cost** per arm, from `agent-run.json`.

## The bars, frozen before it runs

1. **D426 works:** arm A right by the key on **at least 6 of 10** features.
2. **Slicing stays (D426 (3), D320):** arm A right by the key on more features than arm B, or on as many for fewer
   tokens. Otherwise the slicer's default becomes one slice per feature, and slicing is kept only behind a measured
   need (D343).
3. Reported, no bar: wrong-tests count per arm; levels the writer chose; tests the approver stand-in changed.

## Price

From D345 on Sonarr: a fixer call averaged about $0.06 (12 bugs for $0.70), a reproducer about $0.28. Per feature,
expected: test writer about $0.30, approver stand-in about $0.05, arm A about $0.15 (one or two slices), arm B about
$0.10: **about $0.60 a feature, about $6 for ten.** Every call has its own cap (at most about $8 a feature if each one
spent all of it), so the run's hard stop is **`--max-cost 15`**; the owner's earlier estimate was $10–25.

The run also runs the file finder before the test writer (`ticket-run.sh`, as the product does; about $0.05–0.10 a
feature), so **about $6–7 for ten**, the hard stop unchanged.

## Built 2026-11-20 (D449), free

`setup.sh` (sealed checkouts, keys, manifest, tickets, the pre-checks: 10 kept), `keyrun.py`, the approver stand-in
(`approver.sh`, `prompts/approver.*`), `run.sh` (the run and arm B's switch: one slice, the call's cap doubled, the
slice's cap $4) and `score.py`, with fake-`claude` driver tests. How to run them: `README.md`.
