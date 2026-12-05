# Bar 1b, run 2026-12-05: passed

Phase 7b layer 1's dependency check (`stangent release plan`) on 10 real Sonarr commit pairs, method D632, scripts in
`benchmark/releases/`. Free. About 3 minutes a pair.

**Result:** 3 of 10 pairs don't build without the earlier commit; the plan flagged all 3 as "added" before any build
(missed 0). 7 build and pass; none was flagged (false flags 0 of 10, bar: at most 3). No "changed" finding on the 7.

| List | B (later) | Truth: `uat` + B | Flagged | What the plan named | The build's own error |
|---|---|---|---|---|---|
| uses | `781c0c4f67` Trakt Smart Import List | doesn't build | ✅ added | `TraktRequestGeneratorBase.GetFilterParameters`, `SetResource`, `_pageSize`, … (A added the base class) | CS0246 `TraktRequestGeneratorBase<>` not found |
| uses | `5821e40d49` media info in Kodi metadata | builds and passes | no | — | — |
| uses | `f4b9b30978` v5 Quality Profiles endpoints | builds and passes | no | — | — |
| uses | `f963a0d972` v5 Release Profiles endpoints | doesn't build | ✅ added | `ReleaseProfile.ExcludedTags` (and the constructor, changed) | CS0117 `ReleaseProfile` has no `ExcludedTags` |
| uses | `e9011011ed` v5 UI settings endpoints | doesn't build | ✅ added | `IConfigService.TimeZone` ✅, `ConfigService.TimeZone` 🟡 through the interface | CS1061 `IConfigService` has no `TimeZone` |
| same file | `465b5192ac` Remember Me for OIDC login | builds and passes | no | — | — |
| same file | `f416c322b8` refresh queue on changed download clients | builds and passes | no | — | — |
| same file | `3b1ce6dedf` qBittorrent inactive seeding limit | builds and passes | no | — | — |
| same file | `69fd6f1344` On Import Complete notification | builds and passes | no | — | — |
| same file | `94a76f1f1f` pushed releases, indexer not found | builds and passes | no | — | — |

Skipped as D632 (3) says, because `dev` (A then B) didn't build on its own: `f1513a82ec`, `1825cda1dc`, `dd6533c18a`
(each needs other commits between A and B). Every test class B changed that ran passed; `tests fail` never happened.

**Frozen before the run:** the sha256 of `pick_pairs.py`, `run_pairs.py` and `pairs.json` are in D632, recorded before
the run (the owner hadn't yet approved a commit); the files here match them. `run_pairs.py` was smoke-tested first on a
pair outside the list. The CLI was a copy built before the fresh check's fixes (D631); those fixes don't touch the
dependency check on a history with no merges, as Sonarr's is.

**What it doesn't show:** pairs where B conflicts without A are left to layer 2 (D632 (2)); in Sonarr's history most
same-file pairs are such (improvements.md RL.1). Five "uses" and five "same file" pairs are a small sample.

Files: `pairs.json` (the candidates), `results.json` (each pair, truth, findings, build errors), `plan-<B>.json` (each plan).
