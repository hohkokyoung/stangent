# Features through the loop, measured (D426 (5))

Do Stangent's acceptance tests capture a real feature, and does slicing pay? The design, the bars and the price are in
`plan.md` (frozen 2026-11-20, before anything ran); the calls the harness build made are D449
(`decisions/6-overhaul.md`).

| file | what it is |
|---|---|
| `candidates.tsv` | the candidates in order; `spare` rows only fill in while fewer than ten pass the pre-checks |
| `setup.sh` | free: seals each candidate, saves its key and ticket, runs the pre-checks (`precheck.json`) |
| `keyrun.py` | runs a key on a throwaway copy and prints counts only (used by `setup.sh` and `score.py`) |
| `approver.sh`, `prompts/approver.*` | the approver stand-in: a fresh Sonnet call, keep or change per test, one round of changes |
| `answerer.sh`, `prompts/answerer.*` | D471: when the writer asks questions, a fresh Sonnet call answers as the developer would, from the developers' commit (message and code change, never its tests), in the run's own copy of the ticket; the pull reads it back. **Biased toward the key:** `score.py` counts these features apart |
| `prompts/key-adapter.*` (in `score.py`, `keyrun.py adapt-input`, `run --adapted`) | D479: a key that fails only to compile is run again with its names adapted to the arm's: a Sonnet call with no tools rewrites names and calls only, and code refuses any changed literal, test attribute or count of assertions. Its inputs and answers stay in the private logs folder; counted apart as "right with names adapted", no bar |
| `run.sh` | the run: `prepare` (free), `run` (paid), `score` (free) |
| `score.py` | green, right by the key, wrong tests, tokens and cost per arm, the frozen bars |
| `configs/` | the `stangent.yaml` each sealed checkout gets (untracked there) |
| `tickets/` | the replay fixtures: each issue as GitHub returned it (`github.json`, fetched once) and as Jira would (`raw/`) |
| `sealed/` | **the keys. Never open them.** `<id>.patch` is the commit's test-file diff; `manifest.json` its SHA-256 and the sealed checkout's tree. Read only by code that prints counts |

Tests with fakes (no model, build or GitHub): `FeatureBenchDriverTests.cs` in `tests/Stangent.Core.Tests`.

## Where things live

- Sealed checkouts: `~/Projects/stangent-bench/features/<id>/`, one commit each (`git archive <commit>^`), never inside the
  benchmark clones. Sonarr comes from `~/Projects/stangent-bench/sonarr`, Kavita from `~/Projects/stangent-bench/kavita-history` (a
  full-history clone; the benchmark's Kavita clone has 7 commits).
- Build logs and test results, which name the key's tests: `~/Projects/stangent-bench/features-logs/<id>/`, outside this repo and
  every checkout. The copies the keys were built in are removed after each check.

## Steps

```bash
benchmark/features/setup.sh                       # free: seal + pre-checks until 10 are kept (done 2026-11-20)
git add benchmark/features && git commit          # the keys sealed before the run (owner's OK); run.sh refuses otherwise
benchmark/features/run.sh benchmark/results/<date>-features prepare               # free: stangent build, graphs, tickets
benchmark/features/run.sh benchmark/results/<date>-features run --max-cost 15     # paid, asked first
benchmark/features/run.sh benchmark/results/<date>-features score                 # free: the key on each arm, the bars
```

`run` resumes: a step already recorded is skipped, and the ledger in `<out>/.ledger` keeps the cap across resumes.
`--only S3,K1` and `--arms A` narrow it. Arm B's switch is this script's alone: it writes a one-slice `slices.json` and
doubled call caps into the checkout's untracked `stangent.yaml`, and puts both back after the arm.

## Pre-checks, 2026-11-20

Ten kept: S2–S8, K1 (Kavita's Chinese volume and chapter parsing, issue #1275) and spares S9, S10. S1 dropped: its key
fails 1 of its 3 tests on the developers' own commit here. S2 and S7 fail on the parent by not compiling (their keys
call names the ticket may not give); the others by failing assertions. Six candidates and K1 target .NET 6 and run on
the .NET 8 runtime (`DOTNET_ROLL_FORWARD=Major`), the same way in the pre-check and the run.
