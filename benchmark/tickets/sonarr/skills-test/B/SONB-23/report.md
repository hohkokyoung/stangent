# SONB-23 · fixed

every check passed.

- **Branch:** `stangent/fix-SONB-23` from `2879557`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/fix/SONB-23/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.29 of the ticket's $3 (the proof $0.18); 2 fixer call(s)

## Plan

- `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV2.cs` · `Sonarr.Core|M:NzbDrone.Core.Download.Clients.QBittorrent.QBittorrentProxyV2.AuthenticateClient(NzbDrone.Common.Http.HttpRequestBuilder,NzbDrone.Core.Download.Clients.QBittorrent.QBittorrentSettings,System.Boolean)` · why: failing test `NzbDrone.Api.Test.QBittorrentTests.QBittorrentProxyAuthFixture.should_reauthenticate_when_username_changes_with_same_password` · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useHistory.ts` and 778 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ❌ failed | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` failed (exit 139) |
| 2 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 2 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 2 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 2 | build | ✅ passed | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` built |
| 2 | tests | ✅ passed | the test passes here and nothing new fails |
| 2 | test-reach | ✅ passed | the proof's test reaches the planned point QBittorrentProxyV2.AuthenticateClient |

## Last failed check: build (round 1)

````text
  Determining projects to restore...
````

## Edited files

- `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV2.cs`

## Same code elsewhere, not changed

The fix replaced these lines, and they still appear here. The test passes either way; check whether the bug lives here too (D360).

- `var authKey = string.Format("{0}:{1}", requestBuilder.BaseUrl, settings.Password);` · `src/NzbDrone.Core/Download/Clients/Deluge/DelugeProxy.cs:308`, `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV1.cs:342`, `src/NzbDrone.Core/Download/Clients/uTorrent/UTorrentProxy.cs:247`

Next: a person reads the diff (`git diff 2879557..stangent/fix-SONB-23`), then pushes and opens the pull request; stangent doesn't (D18, D347).
