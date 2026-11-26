# FEAT-11 · stopped: a check failed after the retry

the tests check failed after the retry: 1 problem(s): 2 test(s) newly failing in `dotnet:src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj`: should_parse_multiple_series_titles("Босх: Спадок (S2E1) / Series: Legacy (S2E1) (2023) WEB-DL 1080p Ukr/Eng | sub Eng","Босх: Спадок","Series: Legacy"), should_parse_single_episode("Series Title [2022] [S25E13] [PL] [720p] [WEB-DL-CZRG] [x264] ","Series Title [2022]",25,13).

- **Branch:** `stangent/feature-FEAT-11` from `c47b470`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/feature/FEAT-11/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.89 of the ticket's $3 (the proof $0.00); 2 fixer call(s)

## Plan

- `src/NzbDrone.Core/Parser/ParserCommon.cs` · `Sonarr.Core|F:NzbDrone.Core.Parser.ParserCommon.PreSubstitutionRegex` · why: ticket "Parse bracketed season/episode tags like `[S01]`, `[S01E02]`, and localized tags like `[Sezon 3]`" · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useEpisodeHistory.ts` and 883 more
- `src/NzbDrone.Core/Parser/Parser.cs` · `Sonarr.Core|M:NzbDrone.Core.Parser.Parser.ParseTitle(System.String)` · why: ticket "Properly isolate 4-digit titles (like `1670`) from following year/season tags" · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useEpisodeHistory.ts` and 887 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 2 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 2 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ❌ failed | 1 problem(s) the fix added: src/NzbDrone.Core/Parser/Parser.cs:761 dotnet-format WHITESPACE: Fix whitespace formatting. Insert '\s'. |
| 2 | plan | ✅ passed | 2 change(s): every point and quote checks out |
| 2 | files | ✅ passed | 2 file(s) edited, each planned or in a planned file's reach |
| 2 | style | ✅ passed | 2 linter run(s) on the changed files, no problem the fix added |
| 2 | build | ✅ passed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:EnableWindowsTargeting=true -p:SolutionDir=/Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/src/ -p:NuGetAudit=false` built |
| 2 | tests | ❌ failed | 1 problem(s): 2 test(s) newly failing in `dotnet:src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj`: should_parse_multiple_series_titles("Босх: Спадок (S2E1) / Series: Legacy (S2E1) (2023) WEB-DL 1080p Ukr/Eng \| sub Eng","Босх: Спадок","Series: Legacy"), should_parse_single_episode("Series Title [2022] [S25E13] [PL] [720p] [WEB-DL-CZRG] [x264] ","Series Title [2022]",25,13) |

## Last failed check: tests (round 2)

````text
passed  NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_parse_secondary_title_after_slash_with_bracketed_episode (this slice's test)
passed  NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_parse_secondary_title_after_slash_with_bracketed_episode_variation (this slice's test)
passed  NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_parse_bracketed_sezon_season_pack (this slice's test)
passed  NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_isolate_numeric_title_from_year_and_season_tag (this slice's test)
passed  NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_isolate_numeric_title_from_year_and_season_tag_variation (this slice's test)
passed  NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_ignore_asterisks_around_year_with_bracketed_season (this slice's test)
passed  NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_ignore_asterisks_around_year_with_bracketed_season_variation (this slice's test)
passed  NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_parse_bracketed_season_tag_season_pack (the guard)
passed  NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_still_parse_real_x_numbering (the guard)
passed  NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_still_parse_plain_scene_episode (the guard)
full run of dotnet:src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj: 2 newly failing
problem: 2 test(s) newly failing in `dotnet:src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj`: should_parse_multiple_series_titles("Босх: Спадок (S2E1) / Series: Legacy (S2E1) (2023) WEB-DL 1080p Ukr/Eng | sub Eng","Босх: Спадок","Series: Legacy"), should_parse_single_episode("Series Title [2022] [S25E13] [PL] [720p] [WEB-DL-CZRG] [x264] ","Series Title [2022]",25,13)
````

## Edited files

- `src/NzbDrone.Core/Parser/Parser.cs`
- `src/NzbDrone.Core/Parser/ParserCommon.cs`

Next: the ticket goes back to a person, with the branch as it is (D343).
