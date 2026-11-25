# SONB-24 · fixed

every check passed.

- **Branch:** `stangent/fix-SONB-24` from `6da13dc`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/fix/SONB-24/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.59 of the ticket's $3 (the proof $0.16); 1 fixer call(s)

## Plan

- `src/NzbDrone.Core/Notifications/NotificationService.cs` · `Sonarr.Core|M:NzbDrone.Core.Notifications.NotificationService.Handle(NzbDrone.Core.Download.DownloadCompletedEvent)` · why: failing test `NzbDrone.Core.Test.NotificationTests.NotificationServiceFixture.should_send_manual_interaction_notification_when_episodes_cannot_be_determined` · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useHistory.ts` and 514 more
- `src/NzbDrone.Core/Notifications/Discord/Discord.cs` · `Sonarr.Core|M:NzbDrone.Core.Notifications.Discord.Discord.GetTitle(NzbDrone.Core.Tv.Series,System.Collections.Generic.List{NzbDrone.Core.Tv.Episode})` · why: ticket "in the event when Episode cannot be determined, fall back to `path` or a placeholder" · reaches: `frontend/src/Activity/Blocklist/Blocklist.tsx`, `frontend/src/Activity/Blocklist/BlocklistFilterModal.tsx`, `frontend/src/Activity/Blocklist/useBlocklist.ts`, `frontend/src/Activity/History/Details/HistoryDetailsModal.tsx`, `frontend/src/Activity/History/History.tsx`, `frontend/src/Activity/History/HistoryFilterModal.tsx`, `frontend/src/Activity/History/HistoryRow.tsx`, `frontend/src/Activity/History/useHistory.ts` and 514 more

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 1 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` built |
| 1 | tests | ✅ passed | the test passes here and nothing new fails |
| 1 | test-reach | ✅ passed | the proof's test reaches the planned point NotificationService.Handle |
| 1 | second-look | ✅ passed | 24 place(s) looked at: 0 fixed, 24 not the same flaw; its edits to `src/NzbDrone.Core/Notifications/Discord/Discord.cs` passed every check again |
| 1 | plan | ✅ passed | 2 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 2 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ✅ passed | 2 linter run(s) on the changed files, no problem the fix added |
| 1 | build | ✅ passed | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` built |
| 1 | tests | ✅ passed | the test passes here and nothing new fails |
| 1 | test-reach | ✅ passed | the proof's test reaches the planned point NotificationService.Handle |
| 1 | standards | ➖ skipped | no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against |

## Standards (D442)

Not run: no committed rule files (CLAUDE.md, .claude/CLAUDE.md, AGENTS.md, .claude/skills/*/SKILL.md, DESIGN.md): nothing to check the change against.

## Edited files

- `src/NzbDrone.Core/Notifications/Discord/Discord.cs`
- `src/NzbDrone.Core/Notifications/NotificationService.cs`

## Same code elsewhere, not changed

The fix replaced these lines, and they still appear here. The test passes either way; check whether the bug lives here too (D360).

- `if (series != null)` · `src/NzbDrone.Core/Notifications/Gotify/Gotify.cs:144`, `src/NzbDrone.Core/Parser/ParsingService.cs:184`, `src/NzbDrone.Core/Parser/ParsingService.cs:437`, `src/NzbDrone.Core/Parser/ParsingService.cs:458`, `src/NzbDrone.Core/Parser/ParsingService.cs:475`, `src/NzbDrone.Core/Parser/ParsingService.cs:492`

Next: a person reads the diff (`git diff 6da13dc..stangent/fix-SONB-24`), then pushes and opens the pull request; stangent doesn't (D18, D347).
