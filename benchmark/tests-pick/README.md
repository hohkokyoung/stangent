# Phase 5's per-change pick: bar 4 (D493 (4), D519 (7))

Frozen 2026-11-27, before any run. Free, no AI.

1. `bar4.py plan <clone> <history> <raw-dir> --window 300 --seed 4`: the first-parent commits before the coverage commit
   that change a non-test `.cs` file, shuffled. Plans committed in `benchmark/results/2026-11-27-tests-pick/<app>/plan.json`
   (SHA-256 in D519) before the run.
2. `bar4.py run <clone> <history> <raw-dir> --stangent <bin>/stangent --max-cases 12 --max-attempts 45 --test-filter <F>
   --dotnet-args <A>` (the repo's `tickets.testFilter` and `tickets.dotnetArgs`):
   - Sonarr: clone `~/Projects/stangent-bench/sonarr-testmap` (history: itself), filter
     `TestCategory!=ManualTest&TestCategory!=WINDOWS&TestCategory!=IntegrationTest&TestCategory!=AutomationTest`, args
     `-p:SolutionDir={root}/src/ -p:NuGetAudit=false`.
   - Kavita: clone `~/Projects/stangent-bench/kavita-testmap` (code = `2d225367`), history `~/Projects/stangent-bench/kavita-history`.
   - The baseline is one unchanged full run in the scratch worktree; broken = failed after the undo, passed there.
   - Not counted (reported): doesn't apply on HEAD, doesn't build, breaks nothing.
   - **Kavita, changed before any counted result (D519 (7)):** only 3 of its 80 planned commits undo cleanly on today's code
     (it moved `API/` into `Kavita.*` in March 2026). On the owner's call it runs the commits made after the coverage commit,
     applied forward (`plan --forward --precheck`: 5 of 21 apply and change product C#), in `~/Projects/stangent-bench/bar4-kavita/`,
     plus the 3 clean undos (`plan --precheck`) in `~/Projects/stangent-bench/bar4-kavita-undo/`. Plans in
     `benchmark/results/2026-11-27-tests-pick/kavita/` (the first plan kept as `plan-before-precheck.json`).
3. **Pass:** over the counted cases of each app, broken tests picked ≥ 95% and the mean share of the suite ≤ 50%.
   **Fail:** D138's one fix attempt.

Raw runs in `~/Projects/stangent-bench/bar4-<app>/` (scratch worktree, trx files); `plan.json`, `log.jsonl` and `summary.json`
copied to `benchmark/results/2026-11-27-tests-pick/<app>/`.

## Rescored after the fresh check (D521)

`rescore.py <clone> <history> <raw-dir> <out.json> --stangent <bin>`: each counted case's change rebuilt and picked again
on the fixed pick; the broken tests stay as the run found them. Results `rescore-d521*.json` beside the logs.
