# SONB-15 · fixed

every check passed.

- **Branch:** `stangent/fix-SONB-15` from `eb0ad5c`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/fix/SONB-15/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.26 of the ticket's $3 (the proof $0.15); 2 fixer call(s)

## Plan

- `src/NzbDrone.Core/CustomFormats/Specifications/ResolutionSpecification.cs` · `Sonarr.Core|T:NzbDrone.Core.CustomFormats.ResolutionSpecificationValidator` · why: failing test `NzbDrone.Api.Test.v3.CustomFormats.ResolutionSpecificationValidationFixture.Validate_accepts_unknown_resolution` · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useEpisodeHistory.ts` and 867 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` built |
| 1 | tests | ❌ failed | not-compiled: this branch doesn't build, and the errors shown aren't in the test: fix the build and verify again |
| 2 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 2 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 2 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 2 | build | ✅ passed | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` built |
| 2 | tests | ✅ passed | the test passes here and nothing new fails |
| 2 | test-reach | ✅ passed | the proof's test reaches the planned point NzbDrone.Core.CustomFormats.ResolutionSpecificationValidator |

## Last failed check: tests (round 1)

````text
{
  "commit": "6b1372d03db48de3b431138a9d8c5587756f2d84-dirty",
  "newFailures": [],
  "othersChecked": false,
  "passed": false,
  "reason": "this branch doesn't build, and the errors shown aren't in the test: fix the build and verify again",
  "result": "not-compiled",
  "runs": [
    {
      "file": null,
      "line": null,
      "message": "  Determining projects to restore...\n",
      "ms": 468,
      "result": "compile-error"
    }
  ],
  "testChanged": null
}
````

## Edited files

- `src/NzbDrone.Core/CustomFormats/Specifications/ResolutionSpecification.cs`

## Same code elsewhere, not changed

The fix replaced these lines, and they still appear here. The test passes either way; check whether the bug lives here too (D360).

- `RuleFor(c => c.Value).NotEmpty();` · `src/NzbDrone.Core/AutoTagging/Specifications/GenreSpecification.cs:15`, `src/NzbDrone.Core/AutoTagging/Specifications/NetworkSpecification.cs:15`, `src/NzbDrone.Core/AutoTagging/Specifications/OriginalCountrySpecification.cs:15`, `src/NzbDrone.Core/CustomFormats/Specifications/IndexerFlagSpecification.cs:13`, `src/NzbDrone.Core/CustomFormats/Specifications/SourceSpecification.cs:12`

Next: a person reads the diff (`git diff eb0ad5c..stangent/fix-SONB-15`), then pushes and opens the pull request; stangent doesn't (D18, D347).
