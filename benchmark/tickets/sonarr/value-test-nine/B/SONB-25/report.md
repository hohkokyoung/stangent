# SONB-25 · fixed

every check passed.

- **Branch:** `stangent/fix-SONB-25` from `f42d43e`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/fix/SONB-25/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.18 of the ticket's $3 (the proof $0.11); 1 fixer call(s)

## Plan

- `src/NzbDrone.Core/Parser/LanguageParser.cs` · `Sonarr.Core|F:NzbDrone.Core.Parser.LanguageParser.LanguageRegex` · why: failing test `NzbDrone.Api.Test.Parser.DualLanguageParsingFixture.should_parse_both_french_and_english_from_fr_eng` · reaches: `frontend/src/AddSeries/AddNewSeries/AddNewSeries.tsx`, `frontend/src/AddSeries/AddNewSeries/AddNewSeriesModal.tsx`, `frontend/src/AddSeries/AddNewSeries/AddNewSeriesModalContent.tsx`, `frontend/src/AddSeries/AddNewSeries/AddNewSeriesSearchResult.tsx`, `frontend/src/AddSeries/AddNewSeries/useAddSeries.ts`, `frontend/src/App/App.tsx`, `frontend/src/App/AppRoutes.tsx`, `frontend/src/App/AppUpdatedModal.tsx` and 514 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` built |
| 1 | tests | ✅ passed | the test passes here and nothing new fails |
| 1 | test-reach | ✅ passed | the proof's test reaches the planned point LanguageParser.LanguageRegex |
| 1 | second-look | ➖ skipped | the bundle lists no place the ticket's value goes (D458) |
| 1 | standards | ➖ skipped | no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against |

## Standards (D442)

Not run: no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against.

## Edited files

- `src/NzbDrone.Core/Parser/LanguageParser.cs`

Next: a person reads the diff (`git diff f42d43e..stangent/fix-SONB-25`), then pushes and opens the pull request; stangent doesn't (D18, D347).
