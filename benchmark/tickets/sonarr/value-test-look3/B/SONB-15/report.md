# SONB-15 · fixed

every check passed.

- **Branch:** `stangent/fix-SONB-15` from `ed6f9e2`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/fix/SONB-15/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.29 of the ticket's $3 (the proof $0.15); 1 fixer call(s)

## Plan

- `src/NzbDrone.Core/CustomFormats/Specifications/ResolutionSpecification.cs` · `Sonarr.Core|M:NzbDrone.Core.CustomFormats.ResolutionSpecificationValidator.#ctor` · why: failing test `NzbDrone.Api.Test.v3.CustomFormats.ResolutionSpecificationValidationFixture.Validate_accepts_unknown_resolution` · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useEpisodeHistory.ts` and 867 more
- `src/NzbDrone.Core/CustomFormats/Specifications/SourceSpecification.cs` · `Sonarr.Core|M:NzbDrone.Core.CustomFormats.SourceSpecificationValidator.#ctor` · why: ticket "Custom format should accept an unknown resolution rule" · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useEpisodeHistory.ts` and 867 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` built |
| 1 | tests | ✅ passed | the test passes here and nothing new fails |
| 1 | test-reach | ✅ passed | the proof's test reaches the planned point ResolutionSpecificationValidator.ctor |
| 1 | second-look | ✅ passed | 5 place(s) looked at: 1 fixed, 4 not the same flaw; its edits to `src/NzbDrone.Core/CustomFormats/Specifications/SourceSpecification.cs` passed every check again |
| 1 | plan | ✅ passed | 2 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 2 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 2 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` built |
| 1 | tests | ✅ passed | the test passes here and nothing new fails |
| 1 | test-reach | ✅ passed | the proof's test reaches the planned point ResolutionSpecificationValidator.ctor |
| 1 | standards | ➖ skipped | no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against |

## Standards (D442)

Not run: no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against.

## Edited files

- `src/NzbDrone.Core/CustomFormats/Specifications/ResolutionSpecification.cs`
- `src/NzbDrone.Core/CustomFormats/Specifications/SourceSpecification.cs`

## Same code elsewhere, not changed

The fix replaced these lines, and they still appear here. The test passes either way; check whether the bug lives here too (D360).

- `RuleFor(c => c.Value).NotEmpty();` · `src/NzbDrone.Core/AutoTagging/Specifications/GenreSpecification.cs:15`, `src/NzbDrone.Core/AutoTagging/Specifications/NetworkSpecification.cs:15`, `src/NzbDrone.Core/AutoTagging/Specifications/OriginalCountrySpecification.cs:15`, `src/NzbDrone.Core/CustomFormats/Specifications/IndexerFlagSpecification.cs:13`

Next: a person reads the diff (`git diff ed6f9e2..stangent/fix-SONB-15`), then pushes and opens the pull request; stangent doesn't (D18, D347).
