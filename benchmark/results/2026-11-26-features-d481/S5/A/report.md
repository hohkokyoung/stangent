# FEAT-5 · fixed

every check passed.

- **Branch:** `stangent/feature-FEAT-5` from `7710ab8`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/feature/FEAT-5/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.74 of the ticket's $3 (the proof $0.00); 2 fixer call(s)

## Plan

- `src/NzbDrone.Core/Parser/Parser.cs` · `Sonarr.Core|F:NzbDrone.Core.Parser.Parser.PreSubstitutionRegex` · why: failing test `NzbDrone.Core.Test.ParserTests.UnclosedYearParenthesisParserFixture.should_not_include_year_with_slash_separated_tags_in_series_title` · reaches: `frontend/src/Store/Actions/Creators/createBatchToggleEpisodeMonitoredHandler.js`, `frontend/src/Store/Actions/Settings/namingExamples.js`, `frontend/src/Store/Actions/addSeriesActions.js`, `frontend/src/Store/Actions/appActions.js`, `frontend/src/Store/Actions/calendarActions.js`, `frontend/src/Store/Actions/commandActions.js`, `frontend/src/Store/Actions/episodeActions.js`, `frontend/src/Store/Actions/episodeFileActions.js` and 481 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:EnableWindowsTargeting=true -p:SolutionDir=/Users/hohkokyoung/stangent-bench/features/S5/.stangent/feature/FEAT-5/worktree/src/ -p:NuGetAudit=false` built |
| 1 | tests | ❌ failed | 2 problem(s): this slice's test `NzbDrone.Core.Test.ParserTests.UnclosedYearParenthesisParserFixture.should_not_include_year_with_slash_separated_tags_in_series_title` failed-on-assertion: Expected string to be "Star Wars Tripulación Perdida" with a length of 29, bu… |
| 2 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 2 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 2 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 2 | build | ✅ passed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:EnableWindowsTargeting=true -p:SolutionDir=/Users/hohkokyoung/stangent-bench/features/S5/.stangent/feature/FEAT-5/worktree/src/ -p:NuGetAudit=false` built |
| 2 | tests | ✅ passed | slice 1's tests pass and nothing else newly fails |
| 2 | test-reach | ✅ passed | a test of this slice reaches the planned point Parser.PreSubstitutionRegex |
| 2 | second-look | ✅ passed | 25 place(s) looked at: 0 fixed, 25 not the same flaw |
| 2 | standards | ➖ skipped | no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against |

## Last failed check: tests (round 1)

````text
failed-on-assertion  NzbDrone.Core.Test.ParserTests.UnclosedYearParenthesisParserFixture.should_not_include_year_with_slash_separated_tags_in_series_title (this slice's test)
failed-on-assertion  NzbDrone.Core.Test.ParserTests.UnclosedYearParenthesisParserFixture.should_not_include_year_with_slash_separated_tags_in_series_title_for_another_series (this slice's test)
passed  NzbDrone.Core.Test.ParserTests.UnclosedYearParenthesisGuardFixture.should_keep_series_title_and_year_for_closed_year_parenthesis (the guard)
passed  NzbDrone.Core.Test.ParserTests.UnclosedYearParenthesisGuardFixture.should_keep_series_title_for_slash_separated_tags_without_year_parenthesis (the guard)
problem: this slice's test `NzbDrone.Core.Test.ParserTests.UnclosedYearParenthesisParserFixture.should_not_include_year_with_slash_separated_tags_in_series_title` failed-on-assertion: Expected string to be "Star Wars Tripulación Perdida" with a length of 29, bu…
problem: this slice's test `NzbDrone.Core.Test.ParserTests.UnclosedYearParenthesisParserFixture.should_not_include_year_with_slash_separated_tags_in_series_title_for_another_series` failed-on-assertion: Expected string to be "Series Title" with a length of 12, but "Series Title (…
````

## Standards (D442)

Not run: no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against.

## Edited files

- `src/NzbDrone.Core/Parser/Parser.cs`

Next: a person reads the diff (`git diff 7710ab8..stangent/feature-FEAT-5`), then pushes and opens the pull request; stangent doesn't (D18, D347).
