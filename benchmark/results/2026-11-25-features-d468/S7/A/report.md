# FEAT-7 · fixed

every check passed.

- **Branch:** `stangent/feature-FEAT-7` from `dcdb129`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/feature/FEAT-7/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.58 of the ticket's $3 (the proof $0.00); 1 fixer call(s)

## Plan

- `src/NzbDrone.Common/Extensions/PathExtensions.cs` · `Sonarr.Common|M:NzbDrone.Common.Extensions.PathExtensions.IsPathValid(System.String)` · why: failing test `NzbDrone.Core.Test.ValidationTests.CrossOsPathValidationFixture.is_path_valid_should_accept_windows_drive_paths_on_any_os` · reaches: `frontend/src/Store/Actions/Creators/createBatchToggleEpisodeMonitoredHandler.js`, `frontend/src/Store/Actions/Settings/namingExamples.js`, `frontend/src/Store/Actions/addSeriesActions.js`, `frontend/src/Store/Actions/calendarActions.js`, `frontend/src/Store/Actions/commandActions.js`, `frontend/src/Store/Actions/episodeActions.js`, `frontend/src/Store/Actions/episodeFileActions.js`, `frontend/src/Store/Actions/episodeHistoryActions.js` and 501 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:EnableWindowsTargeting=true -p:SolutionDir=/Users/hohkokyoung/stangent-bench/features/S7/.stangent/feature/FEAT-7/worktree/src/ -p:NuGetAudit=false` built |
| 1 | tests | ✅ passed | slice 1's tests pass and nothing else newly fails |
| 1 | test-reach | ✅ passed | a test of this slice reaches the planned point PathExtensions.IsPathValid |
| 1 | second-look | ✅ passed | 24 place(s) looked at: 0 fixed, 24 not the same flaw |
| 1 | standards | ➖ skipped | no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against |

## Standards (D442)

Not run: no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against.

## Edited files

- `src/NzbDrone.Common/Extensions/PathExtensions.cs`

## Same code elsewhere, not changed

The fix replaced these lines, and they still appear here. The test passes either way; check whether the bug lives here too (D360).

- `if (OsInfo.IsNotWindows)` · `src/NzbDrone.Common/EnvironmentInfo/AppFolderFactory.cs:217`, `src/NzbDrone.Common/EnvironmentInfo/AppFolderInfo.cs:25`, `src/NzbDrone.Common/EnvironmentInfo/RuntimeInfo.cs:66`, `src/NzbDrone.Core/MediaFiles/EpisodeImport/Specifications/NotUnpackingSpecification.cs:41`, `src/NzbDrone.Core/MediaFiles/MediaFileAttributeService.cs:63`, `src/NzbDrone.Core/Validation/Paths/MappedNetworkDriveValidator.cs:30`, `src/NzbDrone.Host/AccessControl/FirewallAdapter.cs:91`, `src/NzbDrone.Host/Startup.cs:224`, `src/NzbDrone.Test.Common/AutoMoq/AutoMoqer.cs:171`, `src/NzbDrone.Test.Common/StringExtensions.cs:10`

Next: a person reads the diff (`git diff dcdb129..stangent/feature-FEAT-7`), then pushes and opens the pull request; stangent doesn't (D18, D347).
