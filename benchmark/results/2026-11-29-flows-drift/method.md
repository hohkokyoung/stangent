# Layer 3's frozen bar (D177) on Sonarr: why it no longer passes (2026-11-29, free)

Report: `phases/r3-flows.md`, section "D177 rescored on Sonarr, 2026-11-29".

- `score-now.json`: today's flows (`~/stangent-bench/sonarr-fill`, built at `43b67ac479` = Sonarr `0bffefe7c8` plus FSD
  files and an SDK pin, no code change), scored with today's scorer (unchanged since D247). Copied from the D551 check
  (`score-before.json` there).
- `score-at-d247.json`: stangent at `8426762` (D247, the last time all five items passed), `git archive` into a scratch
  folder; a `cp -c -R` copy of `sonarr-fill` with the benchmark's Sonarr config of that time (`sonarr.spec-2c-disprove.yaml`'s
  version, store, ai, detectors and detectorSettings); `graph build --full`, `flows build`, then that commit's scorer.
  Reproduces D247: item 1 the 2 known `goToPage` steps, item 2 262 / 275 = 95.3%.
- `sim-waits-kind.json`: a copy of today's flows with each `waits` step's `kind` changed from `call` to `waits` (118 steps),
  today's scorer. A simulation of proposal A, not a build (item 4 fails only because the files were edited by hand).
- `sim-waits-kind-and-handled.json`: the same, plus Refresh series' `handled` errors copied into its `exits`. A simulation
  of ruling R13, not a scorer change.
