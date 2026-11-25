# SONB-23 · fixed

every check passed.

- **Branch:** `stangent/fix-SONB-23` from `eeae25c`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/fix/SONB-23/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.53 of the ticket's $3 (the proof $0.18); 1 fixer call(s)

## Plan

- `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV2.cs` · `Sonarr.Core|M:NzbDrone.Core.Download.Clients.QBittorrent.QBittorrentProxyV2.AuthenticateClient(NzbDrone.Common.Http.HttpRequestBuilder,NzbDrone.Core.Download.Clients.QBittorrent.QBittorrentSettings,System.Boolean)` · why: failing test `NzbDrone.Api.Test.QBittorrentTests.QBittorrentProxyAuthFixture.should_reauthenticate_when_username_changes_with_same_password` · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useHistory.ts` and 778 more
- `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV1.cs` · `Sonarr.Core|M:NzbDrone.Core.Download.Clients.QBittorrent.QBittorrentProxyV1.AuthenticateClient(NzbDrone.Common.Http.HttpRequestBuilder,NzbDrone.Core.Download.Clients.QBittorrent.QBittorrentSettings,System.Boolean)` · why: ticket "It seems like it re-uses the cookie." · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useHistory.ts` and 778 more
- `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV1.cs` · `Sonarr.Core|M:NzbDrone.Core.Download.Clients.QBittorrent.QBittorrentProxyV1.AuthenticateClient(NzbDrone.Common.Http.HttpRequestBuilder,NzbDrone.Core.Download.Clients.QBittorrent.QBittorrentSettings,System.Boolean)` · why: failing test `NzbDrone.Api.Test.QBittorrentTests.QBittorrentProxyAuthFixture.should_reauthenticate_when_username_changes_with_same_password` · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useHistory.ts` and 778 more
- `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV2.cs` · `Sonarr.Core|M:NzbDrone.Core.Download.Clients.QBittorrent.QBittorrentProxyV2.AuthenticateClient(NzbDrone.Common.Http.HttpRequestBuilder,NzbDrone.Core.Download.Clients.QBittorrent.QBittorrentSettings,System.Boolean)` · why: failing test `NzbDrone.Api.Test.QBittorrentTests.QBittorrentProxyAuthFixture.should_reauthenticate_when_username_changes_with_same_password` · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useHistory.ts` and 778 more
- `src/NzbDrone.Core/Download/Clients/Transmission/TransmissionProxy.cs` · `Sonarr.Core|M:NzbDrone.Core.Download.Clients.Transmission.TransmissionProxy.AuthenticateClient(NzbDrone.Common.Http.HttpRequestBuilder,NzbDrone.Core.Download.Clients.Transmission.TransmissionSettings,System.Boolean)` · why: failing test `NzbDrone.Api.Test.QBittorrentTests.QBittorrentProxyAuthFixture.should_reauthenticate_when_username_changes_with_same_password` · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useHistory.ts` and 778 more
- `src/NzbDrone.Core/Download/Clients/uTorrent/UTorrentProxy.cs` · `Sonarr.Core|M:NzbDrone.Core.Download.Clients.UTorrent.UTorrentProxy.AuthenticateClient(NzbDrone.Common.Http.HttpRequestBuilder,NzbDrone.Core.Download.Clients.UTorrent.UTorrentSettings,System.Boolean)` · why: failing test `NzbDrone.Api.Test.QBittorrentTests.QBittorrentProxyAuthFixture.should_reauthenticate_when_username_changes_with_same_password` · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useHistory.ts` and 778 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 2 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 2 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 2 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` built |
| 1 | tests | ✅ passed | the test passes here and nothing new fails |
| 1 | test-reach | ✅ passed | the proof's test reaches the planned point QBittorrentProxyV2.AuthenticateClient |
| 1 | second-look | ✅ passed | 23 place(s) looked at: 2 fixed, 21 not the same flaw; its edits to `src/NzbDrone.Core/Download/Clients/Transmission/TransmissionProxy.cs`, `src/NzbDrone.Core/Download/Clients/uTorrent/UTorrentProxy.cs` passed every check again |
| 1 | plan | ✅ passed | 6 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 4 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 4 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` built |
| 1 | tests | ✅ passed | the test passes here and nothing new fails |
| 1 | test-reach | ✅ passed | the proof's test reaches the planned point QBittorrentProxyV2.AuthenticateClient |
| 1 | standards | ➖ skipped | no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against |

## Standards (D442)

Not run: no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against.

## Edited files

- `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV1.cs`
- `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV2.cs`
- `src/NzbDrone.Core/Download/Clients/Transmission/TransmissionProxy.cs`
- `src/NzbDrone.Core/Download/Clients/uTorrent/UTorrentProxy.cs`

## Same code elsewhere, not changed

The fix replaced these lines, and they still appear here. The test passes either way; check whether the bug lives here too (D360).

- `var authKey = string.Format("{0}:{1}", requestBuilder.BaseUrl, settings.Password);` · `src/NzbDrone.Core/Download/Clients/Deluge/DelugeProxy.cs:308`

Next: a person reads the diff (`git diff eeae25c..stangent/fix-SONB-23`), then pushes and opens the pull request; stangent doesn't (D18, D347).
