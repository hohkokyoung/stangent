# Releases: bar 1b (Phase 7b, D630, D632)

Does `stangent release plan`'s dependency check (D620, D627) flag a ticket that won't build without one left out?
Measured on real Sonarr history, free.

1. **Pick the pairs** (committed before the run): `pick_pairs.py --repo ~/Projects/stangent-bench/sonarr > pairs.json`. Two lists
   of real commit pairs, B later than A: "uses" (B names a type or member A declared) and "same file" (B changes a file A
   changed, uses nothing A declared). B's patch applies cleanly both on A and on A's parent: a conflict is layer 2's
   (D614). Up to 12 candidates per list, newest first.
2. **Run** (about 10 to 15 minutes a pair): `run_pairs.py --repo ~/Projects/stangent-bench/sonarr --pairs pairs.json --work
   ~/Projects/stangent-bench/sonarr-release-1b --stangent "dotnet ~/Projects/stangent-bench/stangent-bin-release1b/stangent.dll" --out
   benchmark/results/<date>-release-1b`. Per pair: `uat` = A's parent, `dev` = A (SON-1) then B (SON-2); `dev` must build
   or the pair is skipped; the plan for SON-2 alone; the truth, `uat` + B built, then B's own test classes run.
3. **Score:** a pair is flagged when the plan says SON-2 needs SON-1, kind "added". Every pair that doesn't build must be
   flagged; flagged pairs that build and pass are false flags, at most 3 of 10. "Changed" findings are counted, not scored
   (D627: the release runs on the target's older version, often fine).

Needs: the Sonarr clone, the .NET 10 SDK (a .NET 8 tree is built by it; `DOTNET_ROLL_FORWARD=Major` for its tests), Python 3.
The run writes only to its worktree, its `release1b/*` branches and the maps folder beside the worktree.
