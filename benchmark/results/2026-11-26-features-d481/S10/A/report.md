# FEAT-11 · stopped: a check failed after the retry

the tests check failed after the retry: 2 problem(s): this slice's test `NzbDrone.Core.Test.ParserTests.PolishTrackerYearAndGuardsFixture.should_parse_year_from_polish_season_pack("KAOS *2024* [S01] [10Bit HDR] [1080p.WEB-DL.H265.EAC3-FT] [ENG-Lektor PL] [Alusia]","KAOS",2024)` failed-on-assertion: Expected string to be the same string, but they differ at index 4:
       ↓ (….

- **Branch:** `stangent/feature-FEAT-11` from `c47b470`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/feature/FEAT-11/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.69 of the ticket's $3 (the proof $0.00); 2 fixer call(s)

## Plan

- `src/NzbDrone.Core/Parser/Parser.cs` · `Sonarr.Core|F:NzbDrone.Core.Parser.Parser.ReportTitleRegex` · why: ticket "Parse bracketed season/episode tags like `[S01]`, `[S01E02]`, and localized tags like `[Sezon 3]`" · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useEpisodeHistory.ts` and 887 more
- `src/NzbDrone.Core/Parser/Parser.cs` · `Sonarr.Core|M:NzbDrone.Core.Parser.Parser.ParseMatchCollection(System.Text.RegularExpressions.MatchCollection,System.String)` · why: ticket "Properly isolate 4-digit titles (like `1670`) from following year/season tags" · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useEpisodeHistory.ts` and 887 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 2 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:EnableWindowsTargeting=true -p:SolutionDir=/Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/src/ -p:NuGetAudit=false` built |
| 1 | tests | ❌ failed | 1 problem(s): 5 test(s) newly failing in `dotnet:src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj`: should_parse_absolute_followed_by_standard_as_standard("[Kaleido-subs] Sky Series - 07.5 (S00E01) - (BD 1080p HEVC x265 10-bit Opus 2.0) [A548C980].mkv","Sky Series",7.5d,0,1), should_parse_absolute_followed_by_standard_as_standard("[Thighs] Anime Reincarnation - 17.5 (S00E01) (BD 1080p FLAC AAC) [Dual-Audio] [A6E2110E]","Anime Reincarnation",17.5d,0,1), should_parse_absolute_followed_by_standard_as_standard("[sam] Anime - 15.5 (S00E01) [BD 1080p FLAC] [3E8D676D]","Anime",15.5d,0,1), should_parse_absolute_numbers("[Kaleido-subs] Animation - 12 (S01E12) - (WEB 1080p HEVC x265 10-bit E-AC3 2.0) [1ADD8F6D]","Animation",12,1,12), should_parse_single_episode("Series Title [2022] [S25E13] [PL] [720p] [WEB-DL-CZRG] [x264] ","Series Title [2022]",25,13) |
| 2 | plan | ✅ passed | 2 change(s): every point and quote checks out |
| 2 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 2 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 2 | build | ✅ passed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:EnableWindowsTargeting=true -p:SolutionDir=/Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/src/ -p:NuGetAudit=false` built |
| 2 | tests | ❌ failed | 2 problem(s): this slice's test `NzbDrone.Core.Test.ParserTests.PolishTrackerYearAndGuardsFixture.should_parse_year_from_polish_season_pack("KAOS *2024* [S01] [10Bit HDR] [1080p.WEB-DL.H265.EAC3-FT] [ENG-Lektor PL] [Alusia]","KAOS",2024)` failed-on-assertion: Expected string to be the same string, but they differ at index 4:        ↓ (… |

## Last failed check: tests (round 2)

````text
failed-on-assertion  NzbDrone.Core.Test.ParserTests.PolishTrackerYearAndGuardsFixture.should_parse_year_from_polish_season_pack("KAOS *2024* [S01] [10Bit HDR] [1080p.WEB-DL.H265.EAC3-FT] [ENG-Lektor PL] [Alusia]","KAOS",2024) (this slice's test)
failed-other  NzbDrone.Core.Test.ParserTests.PolishTrackerYearAndGuardsFixture.should_parse_year_between_asterisks_with_bracketed_episode (this slice's test)
passed  NzbDrone.Core.Test.ParserTests.PolishTrackerYearAndGuardsFixture.should_parse_year_from_polish_season_pack("1670 (2026) (S03) [MULTi] [1080p] [NF] [WEB-DL] [H.264] [DD5.1-RX] [Serial polski]","1670",2026) (this slice's test)
passed  NzbDrone.Core.Test.ParserTests.PolishTrackerYearAndGuardsFixture.should_parse_numeric_title_with_year_and_bracketed_episode_not_as_16x70 (this slice's test)
passed  NzbDrone.Core.Test.ParserTests.PolishTrackerYearAndGuardsFixture.should_still_parse_standard_episode_formats (the guard)
problem: this slice's test `NzbDrone.Core.Test.ParserTests.PolishTrackerYearAndGuardsFixture.should_parse_year_from_polish_season_pack("KAOS *2024* [S01] [10Bit HDR] [1080p.WEB-DL.H265.EAC3-FT] [ENG-Lektor PL] [Alusia]","KAOS",2024)` failed-on-assertion: Expected string to be the same string, but they differ at index 4:
       ↓ (…
problem: this slice's test `NzbDrone.Core.Test.ParserTests.PolishTrackerYearAndGuardsFixture.should_parse_year_between_asterisks_with_bracketed_episode` failed-other: failed on an assertion at line 25, not the named one at line 26: Expected str…
````

## Edited files

- `src/NzbDrone.Core/Parser/Parser.cs`

Next: the ticket goes back to a person, with the branch as it is (D343).
