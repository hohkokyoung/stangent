# FEAT-4 · fixed

every check passed.

- **Branch:** `stangent/feature-FEAT-4` from `e88dcc9`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/feature/FEAT-4/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.28 of the ticket's $3 (the proof $0.00); 2 fixer call(s)

## Plan

- `src/NzbDrone.Core/Parser/LanguageParser.cs` · `Sonarr.Core|M:NzbDrone.Core.Parser.LanguageParser.ParseLanguages(System.String)` · why: failing test `NzbDrone.Core.Test.ParserTests.LanguageParserOriginalFixture.should_parse_original_language_in_title` · reaches: `frontend/src/Store/Actions/Creators/createBatchToggleEpisodeMonitoredHandler.js`, `frontend/src/Store/Actions/Settings/namingExamples.js`, `frontend/src/Store/Actions/addSeriesActions.js`, `frontend/src/Store/Actions/appActions.js`, `frontend/src/Store/Actions/calendarActions.js`, `frontend/src/Store/Actions/commandActions.js`, `frontend/src/Store/Actions/episodeActions.js`, `frontend/src/Store/Actions/episodeFileActions.js` and 479 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ❌ failed | 1 problem(s) the fix added: src/NzbDrone.Core/Parser/LanguageParser.cs:31 dotnet-format WHITESPACE: Fix whitespace formatting. Delete 1 characters. |
| 2 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 2 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 2 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 2 | build | ✅ passed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:EnableWindowsTargeting=true -p:SolutionDir=/Users/hohkokyoung/stangent-bench/features/S4/.stangent/feature/FEAT-4/worktree/src/ -p:NuGetAudit=false` built |
| 2 | tests | ✅ passed | slice 1's tests pass and nothing else newly fails |
| 2 | test-reach | ✅ passed | a test of this slice reaches the planned point LanguageParser.ParseLanguages |
| 2 | standards | ➖ skipped | no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against |

## Last failed check: style (round 1)

````text
was there  src/NzbDrone.Core/Parser/LanguageParser.cs:29  dotnet-format WHITESPACE: Fix whitespace formatting. Delete 1 characters.
was there  src/NzbDrone.Core/Parser/LanguageParser.cs:30  dotnet-format WHITESPACE: Fix whitespace formatting. Delete 1 characters.
ADDED      src/NzbDrone.Core/Parser/LanguageParser.cs:31  dotnet-format WHITESPACE: Fix whitespace formatting. Delete 1 characters.
````

## Standards (D442)

Not run: no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against.

## Edited files

- `src/NzbDrone.Core/Parser/LanguageParser.cs`

Next: a person reads the diff (`git diff e88dcc9..stangent/feature-FEAT-4`), then pushes and opens the pull request; stangent doesn't (D18, D347).
