# FEAT-6 · stopped: a check failed after the retry

the build check failed after the retry: `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:EnableWindowsTargeting=true -p:SolutionDir=/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/ -p:NuGetAudit=false` failed (exit 1).

- **Branch:** `stangent/feature-FEAT-6` from `600dca0`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/feature/FEAT-6/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.43 of the ticket's $3 (the proof $0.00); 2 fixer call(s)

## Plan

- `src/NzbDrone.Core/Parser/Parser.cs` · `Sonarr.Core|M:NzbDrone.Core.Parser.Parser.ParseMatchCollection(System.Text.RegularExpressions.MatchCollection,System.String)` · why: failing test `NzbDrone.Core.Test.ParserTests.SeasonParserFixture.should_treat_s1e1_8_of_8_as_full_season` · reaches: `frontend/src/Store/Actions/Creators/createBatchToggleEpisodeMonitoredHandler.js`, `frontend/src/Store/Actions/Settings/namingExamples.js`, `frontend/src/Store/Actions/addSeriesActions.js`, `frontend/src/Store/Actions/appActions.js`, `frontend/src/Store/Actions/calendarActions.js`, `frontend/src/Store/Actions/commandActions.js`, `frontend/src/Store/Actions/episodeActions.js`, `frontend/src/Store/Actions/episodeFileActions.js` and 476 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ❌ failed | 1 problem(s) the fix added: src/NzbDrone.Core/Parser/Parser.cs:50 dotnet-format WHITESPACE: Fix whitespace formatting. Delete 1 characters. |
| 2 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 2 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 2 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 2 | build | ❌ failed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:EnableWindowsTargeting=true -p:SolutionDir=/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/ -p:NuGetAudit=false` failed (exit 1) |

## Last failed check: build (round 2)

````text
…Drone.Common/Sonarr.Common.csproj (in 313 ms).
  Restored /Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Core/Sonarr.Core.csproj (in 358 ms).
  Restored /Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Test.Common/Sonarr.Test.Common.csproj (in 363 ms).
  Restored /Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj (in 467 ms).
/Users/hohkokyoung/.nuget/packages/microsoft.build.tasks.git/1.1.1/build/Microsoft.Build.Tasks.Git.targets(25,5): warning : Repository '/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree' has no remote. [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Common/Sonarr.Common.csproj::TargetFramework=net6.0]
/Users/hohkokyoung/.nuget/packages/microsoft.sourcelink.github/1.1.1/build/Microsoft.SourceLink.GitHub.targets(37,5): warning : Unable to determine repository url, the source code won't be available via source link. [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Common/Sonarr.Common.csproj::TargetFramework=net6.0]
/Users/hohkokyoung/.nuget/packages/microsoft.sourcelink.common/1.1.1/build/Microsoft.SourceLink.Common.targets(53,5): warning : Source control information is not available - the generated source link is empty. [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Common/Sonarr.Common.csproj::TargetFramework=net6.0]
  Sonarr.Common -> /Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/_output/net6.0/Sonarr.Common.dll
  The Sentry CLI is not fully configured with authentication, organization, and project.
/Users/hohkokyoung/.nuget/packages/microsoft.build.tasks.git/1.1.1/build/Microsoft.Build.Tasks.Git.targets(25,5): warning : Repository '/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree' has no remote. [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Core/Sonarr.Core.csproj::TargetFramework=net6.0]
/Users/hohkokyoung/.nuget/packages/microsoft.sourcelink.github/1.1.1/build/Microsoft.SourceLink.GitHub.targets(37,5): warning : Unable to determine repository url, the source code won't be available via source link. [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Core/Sonarr.Core.csproj::TargetFramework=net6.0]
/Users/hohkokyoung/.nuget/packages/microsoft.sourcelink.common/1.1.1/build/Microsoft.SourceLink.Common.targets(53,5): warning : Source control information is not available - the generated source link is empty. [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Core/Sonarr.Core.csproj::TargetFramework=net6.0]
/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Core/Parser/Parser.cs(50,62): error SA1000: The keyword 'new' should be followed by a space. (https://github.com/DotNetAnalyzers/StyleCopAnalyzers/blob/master/documentation/SA1000.md) [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Core/Sonarr.Core.csproj::TargetFramework=net6.0]

Build FAILED.

/Users/hohkokyoung/.nuget/packages/microsoft.build.tasks.git/1.1.1/build/Microsoft.Build.Tasks.Git.targets(25,5): warning : Repository '/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree' has no remote. [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Common/Sonarr.Common.csproj::TargetFramework=net6.0]
/Users/hohkokyoung/.nuget/packages/microsoft.sourcelink.github/1.1.1/build/Microsoft.SourceLink.GitHub.targets(37,5): warning : Unable to determine repository url, the source code won't be available via source link. [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Common/Sonarr.Common.csproj::TargetFramework=net6.0]
/Users/hohkokyoung/.nuget/packages/microsoft.sourcelink.common/1.1.1/build/Microsoft.SourceLink.Common.targets(53,5): warning : Source control information is not available - the generated source link is empty. [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Common/Sonarr.Common.csproj::TargetFramework=net6.0]
/Users/hohkokyoung/.nuget/packages/microsoft.build.tasks.git/1.1.1/build/Microsoft.Build.Tasks.Git.targets(25,5): warning : Repository '/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree' has no remote. [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Core/Sonarr.Core.csproj::TargetFramework=net6.0]
/Users/hohkokyoung/.nuget/packages/microsoft.sourcelink.github/1.1.1/build/Microsoft.SourceLink.GitHub.targets(37,5): warning : Unable to determine repository url, the source code won't be available via source link. [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Core/Sonarr.Core.csproj::TargetFramework=net6.0]
/Users/hohkokyoung/.nuget/packages/microsoft.sourcelink.common/1.1.1/build/Microsoft.SourceLink.Common.targets(53,5): warning : Source control information is not available - the generated source link is empty. [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Core/Sonarr.Core.csproj::TargetFramework=net6.0]
/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Core/Parser/Parser.cs(50,62): error SA1000: The keyword 'new' should be followed by a space. (https://github.com/DotNetAnalyzers/StyleCopAnalyzers/blob/master/documentation/SA1000.md) [/Users/hohkokyoung/stangent-bench/features/S6/.stangent/feature/FEAT-6/worktree/src/NzbDrone.Core/Sonarr.Core.csproj::TargetFramework=net6.0]
    6 Warning(s)
    1 Error(s)

Time Elapsed 00:00:04.12
````

## Edited files

- `src/NzbDrone.Core/Parser/Parser.cs`

Next: the ticket goes back to a person, with the branch as it is (D343).
