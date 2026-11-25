# FEAT-2 · stopped: a check failed after the retry

the plan check failed after the retry: the test-wrong claim has 1 problem(s): testWrong: the worktree has edits (src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfo.cs); a test-wrong answer keeps none, so undo them first.

- **Branch:** `stangent/feature-FEAT-2` from `04bf69e`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/feature/FEAT-2/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.69 of the ticket's $3 (the proof $0.00); 2 fixer call(s)

## Plan

- `src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfo.cs` · `Sonarr.Core|M:NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfo.AugmentQuality(NzbDrone.Core.Parser.Model.LocalEpisode,NzbDrone.Core.Download.DownloadClientItem)` · why: ticket "Can Sonarr use the same logic it would use to detect source quality from a filename or title, but also search the metadata?" · reaches: `frontend/src/Store/Actions/Creators/createBatchToggleEpisodeMonitoredHandler.js`, `frontend/src/Store/Actions/Creators/createFetchHandler.js`, `frontend/src/Store/Actions/Settings/namingExamples.js`, `frontend/src/Store/Actions/addSeriesActions.js`, `frontend/src/Store/Actions/calendarActions.js`, `frontend/src/Store/Actions/commandActions.js`, `frontend/src/Store/Actions/customFilterActions.js`, `frontend/src/Store/Actions/episodeActions.js` and 399 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:EnableWindowsTargeting=true -p:SolutionDir=/Users/hohkokyoung/stangent-bench/features/S2/.stangent/feature/FEAT-2/worktree/src/ -p:NuGetAudit=false` built |
| 1 | tests | ❌ failed | 1 problem(s): this slice's test `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.AggregateQualityMetadataSourceFixture.should_not_override_source_stated_in_filename_with_metadata_source` failed-other: failed on an assertion at line 83, not the named one at line 78: Expected res… |
| 2 | plan | ❌ failed | the test-wrong claim has 1 problem(s): testWrong: the worktree has edits (src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfo.cs); a test-wrong answer keeps none, so undo them first |

## Last failed check: plan (round 2)

````text
testWrong: the worktree has edits (src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfo.cs); a test-wrong answer keeps none, so undo them first
````

## Edited files

- `src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfo.cs`

Next: the ticket goes back to a person, with the branch as it is (D343).
