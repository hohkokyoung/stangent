# Instructions

You decide whether existing tests check parts of an app that code could not test by switching them off (D522, D523).

Each path below is a part of the app that some test classes already run (coverage saw them run its line), but nobody has
seen a test fail when it breaks:

- **an early exit**: the app stops early or refuses there (a throw, a return, a catch that answers);
- **a change the main path makes**: a save, a message sent, work queued, a file written, a call to an outside service, whose
  result the code uses, so it can't simply be skipped;
- **the main path of a flow that changes nothing**: the whole usual way through a request that only reads, ending at the
  lines listed (its returns and its last line).

For each pair (a path and one test class), answer whether that class has a test that **would fail if the path stopped
doing what it does**:

- **checks**: one test of that class asserts on the path's own outcome: the error type or message an exit throws, the status
  or value it returns, the thing a change saves, sends or queues (a `Verify` naming that call, a read-back of what was saved),
  or what a read-only path returns (its value, its fields, its count). Give the test method's name (`test`), the assert line
  as `path:line` (`at`, the path from the repo's root, the line in that file) and that line's text copied exactly (`quote`).
  The line must be inside that test method and must be an assert: an `Assert…`, `…Should…`, `Verify…`, `Expect…`/`expect(`,
  or a call to the repo's own assert helper (a method in the test code that asserts). Then say in one plain sentence what
  that assert would see if the path did nothing (`ifBroken`): "Count would be 0, not 3, because nothing was saved".
- **doesnt**: no test of that class asserts on this path's outcome. Say why in one plain sentence (`why`): it only passes
  through, it asserts something else (another event, another call, another field), it asserts nothing about the outcome, or
  its asserts would pass whether or not the path did its work.

Be strict. A test that merely runs the code, or that asserts on something the path doesn't decide, does not check it. A
`Verify` of another event or another method through the same object is not a check of this one. An assert on the exit's
error type counts only when that error is the one this exit throws, not one thrown elsewhere in the same method. When a
path's outcome is the same as another path's (two exits throwing the same error type), the test checks this path only if
its setup reaches this exit's condition.

**Before you answer `checks`, imagine the path doing nothing** (D532): the exit doesn't throw or return, the change's call
isn't made or its result is empty, the read path returns nothing. Then trace where each side of the assert gets its value. If
the assert would still pass, the answer is `doesnt`. Two common ways it still passes:

- **Both sides come from the same place.** The test loads data once, for example in a one-time setup, and then compares two
  values that both come from that load. A count compared with a count from the same fetch matches whatever the call returned.
- **The outcome happens anyway.** The line under test isn't what makes it happen. For example, an ORM saves changes to
  objects it already tracks, so a line marking one as modified changes nothing. Or the value was already what the assert
  expects before the path ran: a default, the seeded data, or an earlier step.

**Read the tests before you answer.** The repo is your current folder; you have Read, Grep and Glob. Start from each pair's
test files, look for the tests that set up the path's condition, and read their asserts; open the path's own code to see what
it does. Keep your reading to what the pairs need. You can't change anything.

Answer every pair exactly once.

# Area 1 · Series

## R1 · a change the main path makes · `src/NzbDrone.Core/Download/TorrentClientBase.cs:151` · flow "Grab Release"

- What happens: calls outside the app: outside HTTP GET through IHttpClient: URL built at runtime
- The line: `.ExecuteAsync(static async (state, token) => await state._httpClient.GetAsync(state.request, token), (_httpClient, request))`
- In method: `DownloadFromWebUrl`
- Why code can't switch it off: its change isn't a statement of its own (a declaration, a returned value or a keyword statement)
- Pairs (does this test class check it?):
  - **R1.1** `NzbDrone.Core.Test.Download.DownloadClientTests.Blackhole.TorrentBlackholeFixture`, test files: `src/NzbDrone.Core.Test/Download/DownloadClientTests/Blackhole/TorrentBlackholeFixture.cs`
  - **R1.2** `NzbDrone.Core.Test.Download.DownloadClientTests.DelugeTests.DelugeFixture`, test files: `src/NzbDrone.Core.Test/Download/DownloadClientTests/DelugeTests/DelugeFixture.cs`
  - **R1.3** `NzbDrone.Core.Test.Download.DownloadClientTests.HadoukenTests.HadoukenFixture`, test files: `src/NzbDrone.Core.Test/Download/DownloadClientTests/HadoukenTests/HadoukenFixture.cs`
  - **R1.4** `NzbDrone.Core.Test.Download.DownloadClientTests.QBittorrentTests.QBittorrentFixture`, test files: `src/NzbDrone.Core.Test/Download/DownloadClientTests/QBittorrentTests/QBittorrentFixture.cs`
  - **R1.5** `NzbDrone.Core.Test.Download.DownloadClientTests.RQBitTests.RQBitFixture`, test files: `src/NzbDrone.Core.Test/Download/DownloadClientTests/RQBitTests/RQBitFixture.cs`

## R2 · a change the main path makes · `src/NzbDrone.Core/Download/UsenetClientBase.cs:54` · flow "Grab Release"

- What happens: calls outside the app: outside HTTP GET through IHttpClient: URL built at runtime
- The line: `.ExecuteAsync(static async (state, token) => await state._httpClient.GetAsync(state.request, token), (_httpClient, request))`
- In method: `Download`
- Why code can't switch it off: its change isn't a statement of its own (a declaration, a returned value or a keyword statement)
- Pairs (does this test class check it?):
  - **R2.1** `NzbDrone.Core.Test.Download.DownloadClientTests.Blackhole.UsenetBlackholeFixture`, test files: `src/NzbDrone.Core.Test/Download/DownloadClientTests/Blackhole/UsenetBlackholeFixture.cs`
  - **R2.2** `NzbDrone.Core.Test.Download.DownloadClientTests.DownloadStationTests.UsenetDownloadStationFixture`, test files: `src/NzbDrone.Core.Test/Download/DownloadClientTests/DownloadStationTests/UsenetDownloadStationFixture.cs`
  - **R2.3** `NzbDrone.Core.Test.Download.DownloadClientTests.NzbVortexTests.NzbVortexFixture`, test files: `src/NzbDrone.Core.Test/Download/DownloadClientTests/NzbVortexTests/NzbVortexFixture.cs`
  - **R2.4** `NzbDrone.Core.Test.Download.DownloadClientTests.NzbgetTests.NzbgetFixture`, test files: `src/NzbDrone.Core.Test/Download/DownloadClientTests/NzbgetTests/NzbgetFixture.cs`
  - **R2.5** `NzbDrone.Core.Test.Download.DownloadClientTests.SabnzbdTests.SabnzbdFixture`, test files: `src/NzbDrone.Core.Test/Download/DownloadClientTests/SabnzbdTests/SabnzbdFixture.cs`

## R3 · a change the main path makes · `src/NzbDrone.Core/Download/DownloadService.cs:186` · flow "Grab Release"

- What happens: sends EpisodeGrabbedEvent
- The line: `var episodeGrabbedEvent = new EpisodeGrabbedEvent(remoteEpisode);`
- In method: `DownloadReport`
- Why code can't switch it off: its change isn't a statement of its own (a declaration, a returned value or a keyword statement)
- Pairs (does this test class check it?):
  - **R3.1** `NzbDrone.Core.Test.Download.DownloadServiceFixture`, test files: `src/NzbDrone.Core.Test/Download/DownloadServiceFixture.cs`

## R4 · an early exit · `src/NzbDrone.Core/Download/DownloadService.cs:160` · flow "Grab Release"

- What happens: throws an exception
- The line: `throw;`
- In method: `DownloadReport`
- Why code can't switch it off: a bare rethrow in a `catch` that names no variable, so the caught error can't be wrapped
- Pairs (does this test class check it?):
  - **R4.1** `NzbDrone.Core.Test.Download.DownloadServiceFixture`, test files: `src/NzbDrone.Core.Test/Download/DownloadServiceFixture.cs`

## R5 · an early exit · `src/NzbDrone.Core/Download/TorrentClientBase.cs:86` · flow "Grab Release"

- What happens: throws an exception
- The line: `throw;`
- In method: `Download`
- Why code can't switch it off: a bare rethrow in a `catch` that names no variable, so the caught error can't be wrapped
- Pairs (does this test class check it?):
  - **R5.1** `NzbDrone.Core.Test.Download.DownloadClientTests.TorrentClientBaseTests.TorrentClientBaseFixture`, test files: `src/NzbDrone.Core.Test/Download/DownloadClientTests/TorrentClientBaseTests/TorrentClientBaseFixture.cs`

## R6 · an early exit · `src/NzbDrone.Core/Download/NzbValidationService.cs:60` · flow "Grab Release"

- What happens: throws an exception
- The line: `throw;`
- In method: `Validate`
- Why code can't switch it off: a bare rethrow in a `catch` that names no variable, so the caught error can't be wrapped
- Pairs (does this test class check it?):
  - **R6.1** `NzbDrone.Core.Test.Download.NzbValidationServiceFixture`, test files: `src/NzbDrone.Core.Test/Download/NzbValidationServiceFixture.cs`

## R7 · a change the main path makes · `src/NzbDrone.Core/Download/FailedDownloadService.cs:142` · flow "Mark as Failed"

- What happens: sends DownloadFailedEvent
- The line: `var downloadFailedEvent = new DownloadFailedEvent`
- In method: `PublishDownloadFailedEvent`
- Why code can't switch it off: its change isn't a statement of its own (a declaration, a returned value or a keyword statement)
- Pairs (does this test class check it?):
  - **R7.1** `NzbDrone.Core.Test.Download.FailedDownloadServiceTests.ProcessFailedFixture`, test files: `src/NzbDrone.Core.Test/Download/FailedDownloadServiceTests/ProcessFailedFixture.cs`

## R8 · a change the main path makes · `src/NzbDrone.Core/Tv/SeriesService.cs:236` · flow "Save"

- What happens: saves Series
- The line: `var updatedSeries = _seriesRepository.Update(series);`
- In method: `UpdateSeries`
- Why code can't switch it off: its change isn't a statement of its own (a declaration, a returned value or a keyword statement)
- Pairs (does this test class check it?):
  - **R8.1** `NzbDrone.Core.Test.TvTests.SeriesServiceTests.UpdateSeriesFixture`, test files: `src/NzbDrone.Core.Test/TvTests/SeriesServiceTests/UpdateSeriesFixture.cs`
  - **R8.2** `NzbDrone.Core.Test.TvTests.SeriesServiceTests.UpdateSingleSeriesFixture`, test files: `src/NzbDrone.Core.Test/TvTests/SeriesServiceTests/UpdateSingleSeriesFixture.cs`

# Output schema

```json
{
  "$schema": "http://json-schema.org/draft-07/schema#",
  "$id": "urn:stangent:schema:tests-read-output:v1",
  "title": "What stangent-check-reader returns (D522, D523 (3))",
  "description": "For each pair the input lists (R1.1, R1.2, …): `checks` when the test class has a test that would fail if the path stopped doing what it does, with that test method's name (`test`), where its assert line is (`at`, path:line) and the line's text (`quote`), and what that assert would see if the path did nothing (`ifBroken`, D532); or `doesnt` with one plain sentence saying what the class leaves unchecked (`why`). Code keeps `checks` only when the quoted line is inside a test method of that class, holds the quote, is an assert (an Assert, Should, Verify or Expect, or a call to the repo's own assert helper) and coverage shows the class running the path; one retry, then a failing pair stays partly tested.",
  "type": "object",
  "required": ["pairs"],
  "additionalProperties": false,
  "properties": {
    "pairs": {
      "type": "array",
      "maxItems": 400,
      "items": {
        "type": "object",
        "required": ["pair", "answer"],
        "additionalProperties": false,
        "properties": {
          "pair": { "description": "The pair's id as the input lists it: R1.1, R1.2, …", "type": "string", "pattern": "^R[0-9]+\\.[0-9]+$" },
          "answer": { "description": "checks: a test of this class asserts what the path does; doesnt: none does.", "enum": ["checks", "doesnt"] },
          "test": { "description": "For checks: the test method's name, as written in the test file.", "type": "string", "maxLength": 300 },
          "at": { "description": "For checks: the assert line, `path:line`, the path as the repo writes it from its root.", "type": "string", "maxLength": 400 },
          "quote": { "description": "For checks: the assert line's text, copied from that line (10 characters or more).", "type": "string", "maxLength": 600 },
          "ifBroken": { "description": "For checks (D532): one plain sentence, what that assert would see if the path did nothing (the exit didn't throw or return, the change didn't happen, the read path returned nothing) and so why it would fail.", "type": "string", "maxLength": 400 },
          "why": { "description": "For doesnt: one plain sentence, what the class's tests leave unchecked about this path.", "type": "string", "maxLength": 400 }
        }
      }
    }
  }
}
```
