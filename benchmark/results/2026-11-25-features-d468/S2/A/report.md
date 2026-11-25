# FEAT-2 · fixed

every check passed.

- **Branch:** `stangent/feature-FEAT-2` from `04bf69e`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/feature/FEAT-2/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.74 of the ticket's $3 (the proof $0.00); 1 fixer call(s)

## Plan

- `src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoModel.cs` · `Sonarr.Core|T:NzbDrone.Core.MediaFiles.MediaInfo.MediaInfoModel` · why: ticket "The tag is found in the Movie Name metadata tag most often in my experience" · reaches: `frontend/src/Store/Actions/Creators/createBatchToggleEpisodeMonitoredHandler.js`, `frontend/src/Store/Actions/Creators/createFetchHandler.js`, `frontend/src/Store/Actions/Settings/namingExamples.js`, `frontend/src/Store/Actions/addSeriesActions.js`, `frontend/src/Store/Actions/calendarActions.js`, `frontend/src/Store/Actions/commandActions.js`, `frontend/src/Store/Actions/customFilterActions.js`, `frontend/src/Store/Actions/episodeActions.js` and 570 more
- `src/NzbDrone.Core/MediaFiles/MediaInfo/VideoFileInfoReader.cs` · `Sonarr.Core|M:NzbDrone.Core.MediaFiles.MediaInfo.VideoFileInfoReader.GetMediaInfo(System.String)` · why: ticket "The tag is found in the Movie Name metadata tag most often in my experience" · reaches: `frontend/src/Store/Actions/Creators/createBatchToggleEpisodeMonitoredHandler.js`, `frontend/src/Store/Actions/Creators/createFetchHandler.js`, `frontend/src/Store/Actions/Settings/namingExamples.js`, `frontend/src/Store/Actions/addSeriesActions.js`, `frontend/src/Store/Actions/calendarActions.js`, `frontend/src/Store/Actions/commandActions.js`, `frontend/src/Store/Actions/customFilterActions.js`, `frontend/src/Store/Actions/episodeActions.js` and 400 more
- `src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfo.cs` · `Sonarr.Core|M:NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfo.AugmentQuality(NzbDrone.Core.Parser.Model.LocalEpisode,NzbDrone.Core.Download.DownloadClientItem)` · why: failing test `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoFixture.should_return_source_from_media_info_title` · reaches: `frontend/src/Store/Actions/Creators/createBatchToggleEpisodeMonitoredHandler.js`, `frontend/src/Store/Actions/Creators/createFetchHandler.js`, `frontend/src/Store/Actions/Settings/namingExamples.js`, `frontend/src/Store/Actions/addSeriesActions.js`, `frontend/src/Store/Actions/calendarActions.js`, `frontend/src/Store/Actions/commandActions.js`, `frontend/src/Store/Actions/customFilterActions.js`, `frontend/src/Store/Actions/episodeActions.js` and 399 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 3 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 3 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 3 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:EnableWindowsTargeting=true -p:SolutionDir=/Users/hohkokyoung/stangent-bench/features/S2/.stangent/feature/FEAT-2/worktree/src/ -p:NuGetAudit=false` built |
| 1 | tests | ✅ passed | slice 1's tests pass and nothing else newly fails |
| 1 | test-reach | ✅ passed | a test of this slice reaches the planned point NzbDrone.Core.MediaFiles.MediaInfo.MediaInfoModel |
| 1 | second-look | ✅ passed | 25 place(s) looked at: 0 fixed, 25 not the same flaw |
| 1 | standards | ➖ skipped | no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against |

## Standards (D442)

Not run: no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against.

## Edited files

- `src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfo.cs`
- `src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoModel.cs`
- `src/NzbDrone.Core/MediaFiles/MediaInfo/VideoFileInfoReader.cs`

## Same code elsewhere, not changed

The fix replaced these lines, and they still appear here. The test passes either way; check whether the bug lives here too (D360).

- `if (width >= 1800 || height >= 1000)` · `src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfo.cs:38`
- `if (width >= 1200 || height >= 700)` · `src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfo.cs:43`
- `if (width > 0 && height > 0)` · `src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfo.cs:48`

Next: a person reads the diff (`git diff 04bf69e..stangent/feature-FEAT-2`), then pushes and opens the pull request; stangent doesn't (D18, D347).
