# SONB-12 · fixed

every check passed.

- **Branch:** `stangent/fix-SONB-12` from `687ac8e`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/fix/SONB-12/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.63 of the ticket's $3 (the proof $0.42); 1 fixer call(s)

## Plan

- `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs` · `Sonarr.Core|M:NzbDrone.Core.MediaFiles.EpisodeImport.Manual.ManualImportService.ProcessFile(System.String,System.String,System.String,System.String,NzbDrone.Core.Tv.Series)` · why: failing test `NzbDrone.Api.Test.ManualImportServiceFolderLookupFixture.should_use_series_found_by_folder_name_when_full_relative_path_lookup_fails` · reaches: `frontend/src/Activity/Queue/Queue.tsx`, `frontend/src/Activity/Queue/QueueRow.tsx`, `frontend/src/App/App.tsx`, `frontend/src/App/AppRoutes.tsx`, `frontend/src/InteractiveImport/Interactive/InteractiveImportModalContent.tsx`, `frontend/src/InteractiveImport/InteractiveImportModal.tsx`, `frontend/src/InteractiveImport/useInteractiveImport.ts`, `frontend/src/Series/Details/SeriesDetails.tsx` and 32 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` built |
| 1 | tests | ✅ passed | the test passes here and nothing new fails |
| 1 | test-reach | ✅ passed | the proof's test reaches the planned point ManualImportService.ProcessFile |
| 1 | second-look | ✅ passed | 20 place(s) looked at: 0 fixed, 20 not the same flaw |
| 1 | standards | ➖ skipped | no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against |

## Standards (D442)

Not run: no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against.

## Edited files

- `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs`

## Same code elsewhere, not changed

The fix replaced these lines, and they still appear here. The test passes either way; check whether the bug lives here too (D360).

- `_parsingService.GetSeries(relativeFile.Split('\\', '/')[0]);` · `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs:310`

Next: a person reads the diff (`git diff 687ac8e..stangent/fix-SONB-12`), then pushes and opens the pull request; stangent doesn't (D18, D347).
