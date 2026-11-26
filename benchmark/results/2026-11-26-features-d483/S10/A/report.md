# FEAT-11 · fixed

every check passed.

- **Branch:** `stangent/feature-FEAT-11` from `c47b470`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/feature/FEAT-11/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $1.11 of the ticket's $3 (the proof $0.00); 2 fixer call(s), 1 reviewer call(s) for the standards check

## Plan

- `src/NzbDrone.Core/Parser/Parser.cs` · `Sonarr.Core|M:NzbDrone.Core.Parser.Parser.ParseTitle(System.String)` · why: ticket "Strip or recognize secondary localized titles separated by `/`" · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useEpisodeHistory.ts` and 887 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ❌ failed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:EnableWindowsTargeting=true -p:SolutionDir=/Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/src/ -p:NuGetAudit=false` failed (exit 1) |
| 2 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 2 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 2 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 2 | build | ✅ passed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:EnableWindowsTargeting=true -p:SolutionDir=/Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/src/ -p:NuGetAudit=false` built |
| 2 | tests | ✅ passed | slice 1's tests pass and nothing else newly fails |
| 2 | test-reach | ✅ passed | a test of this slice reaches the planned point Parser.ParseTitle |
| 2 | second-look | ✅ passed | 24 place(s) looked at: 0 fixed, 24 not the same flaw |
| 2 | standards | ✅ passed | the reviewer found no added line breaking the repo's 1 rule file(s) |

## Last failed check: build (round 1)

````text
  Determining projects to restore...
  Restored /Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/src/NzbDrone.Common/Sonarr.Common.csproj (in 194 ms).
  Restored /Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/src/NzbDrone.Core/Sonarr.Core.csproj (in 250 ms).
  Restored /Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/src/NzbDrone.Test.Common/Sonarr.Test.Common.csproj (in 250 ms).
  Restored /Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj (in 274 ms).
  Sonarr.Common -> /Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/_output/net10.0/Sonarr.Common.dll
/Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/src/NzbDrone.Core/Parser/Parser.cs(724,36): error CA1845: Use span-based 'string.Concat' and 'AsSpan' instead of 'Substring' (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1845) [/Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/src/NzbDrone.Core/Sonarr.Core.csproj::TargetFramework=net10.0]

Build FAILED.

/Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/src/NzbDrone.Core/Parser/Parser.cs(724,36): error CA1845: Use span-based 'string.Concat' and 'AsSpan' instead of 'Substring' (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1845) [/Users/hohkokyoung/stangent-bench/features/S10/.stangent/feature/FEAT-11/worktree/src/NzbDrone.Core/Sonarr.Core.csproj::TargetFramework=net10.0]
    0 Warning(s)
    1 Error(s)

Time Elapsed 00:00:03.90
````

## Standards (D442)

The change was checked against the repo's 1 committed rule file(s): `AGENTS.md`. Whether a line breaks a rule is the reviewer agent's judgment (`stangent-skill-reviewer`, an AI); code checked each finding it kept: the rule quoted word for word from a rule file, the line one the change adds and holding the quoted code. A kept finding fails the check and goes back to the fixer.

- **Slice 1, round 2:** no rule broken

## Edited files

- `src/NzbDrone.Core/Parser/Parser.cs`

Next: a person reads the diff (`git diff c47b470..stangent/feature-FEAT-11`), then pushes and opens the pull request; stangent doesn't (D18, D347).
