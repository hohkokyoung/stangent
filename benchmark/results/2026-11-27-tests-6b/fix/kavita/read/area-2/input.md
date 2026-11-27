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

# Area 2 · Customize

## R1 · a change the main path makes · `Kavita.Services/VersionUpdaterService.cs:642` · flow "Activate License"

- What happens: calls GET https://api.github.com/repos/Kareadita/Kavita/releases outside the app
- The line: `var update = await GithubAllReleasesUrl`
- In method: `GetGithubReleases`
- Why code can't switch it off: its change isn't a statement of its own (a declaration, a returned value or a keyword statement)
- Pairs (does this test class check it?):
  - **R1.1** `Kavita.Services.Tests.VersionUpdaterServiceTests`, test files: `Kavita.Services.Tests/VersionUpdaterServiceTests.cs`

## R2 · a change the main path makes · `Kavita.Services/VersionUpdaterService.cs:240` · flow "Activate License"

- What happens: calls outside the app: outside HTTP GET through Flurl: URL built at runtime
- The line: `var commits = await GithubBranchCommitsUrl`
- In method: `GetNightlyReleases`
- Why code can't switch it off: its change isn't a statement of its own (a declaration, a returned value or a keyword statement)
- Pairs (does this test class check it?):
  - **R2.1** `Kavita.Services.Tests.VersionUpdaterServiceTests`, test files: `Kavita.Services.Tests/VersionUpdaterServiceTests.cs`

## R3 · a change the main path makes · `Kavita.Services/TaskScheduler.cs:573` · flow "Apply"

- What happens: queues TaskScheduler.EnqueueScanLibrary through BackgroundJob.Schedule through ScanJobQueue.Schedule, which runs later, in the background (delayed)
- The line: `delayedJobId = ScanJobQueue.Schedule(() => EnqueueScanLibrary(libraryId, force), runAt);`
- In method: `EnqueueScanLibrary`
- Why code can't switch it off: its change's result is used (assigned, or a lambda)
- Pairs (does this test class check it?):
  - **R3.1** `Kavita.Services.Tests.ScannerServiceScanFolderDedupeTests`, test files: `Kavita.Services.Tests/ScannerServiceScanFolderDedupeTests.cs`

## R4 · a change the main path makes · `Kavita.Database/Repositories/AppUserProgressRepository.cs:51` · flow "Apply"

- What happens: saves AppUserProgresses
- The line: `var progressRemoved = await context.AppUserProgresses`
- In method: `CleanupAbandonedChapters`
- Why code can't switch it off: its change isn't a statement of its own (a declaration, a returned value or a keyword statement)
- Pairs (does this test class check it?):
  - **R4.1** `Kavita.Services.Tests.CleanupServiceTests`, test files: `Kavita.Services.Tests/CleanupServiceTests.cs`
  - **R4.2** `Kavita.Services.Tests.SeriesServiceTests`, test files: `Kavita.Services.Tests/SeriesServiceTests.cs`

## R5 · a change the main path makes · `Kavita.Database/Repositories/ScrobbleEventRepository.cs:238` · flow "Disconnect"

- What happens: saves ScrobbleRuleHistory
- The line: `return context.ScrobbleRuleHistory`
- In method: `PurgeRuleHistoryForProvider`
- Why code can't switch it off: its change isn't a statement of its own (a declaration, a returned value or a keyword statement)
- Pairs (does this test class check it?):
  - **R5.1** `Kavita.Services.Tests.ScrobbleRuleHistoryTests`, test files: `Kavita.Services.Tests/ScrobbleRuleHistoryTests.cs`

## R6 · a change the main path makes · `Kavita.Database/Repositories/SiteThemeRepository.cs:27` · flow "Set Default"

- What happens: saves SiteTheme
- The line: `context.Entry(siteTheme).State = EntityState.Modified;`
- In method: `Update`
- Why code can't switch it off: its change's result is used (assigned, or a lambda)
- Pairs (does this test class check it?):
  - **R6.1** `Kavita.Services.Tests.SiteThemeServiceTest`, test files: `Kavita.Services.Tests/SiteThemeServiceTests.cs`

## R7 · an early exit · `Kavita.Services/SiteThemeService.cs:523` · flow "Set Default"

- What happens: throws an exception
- The line: `throw;`
- In method: `UpdateDefault`
- Why code can't switch it off: a bare rethrow in a `catch` that names no variable, so the caught error can't be wrapped
- Pairs (does this test class check it?):
  - **R7.1** `Kavita.Services.Tests.SiteThemeServiceTest`, test files: `Kavita.Services.Tests/SiteThemeServiceTests.cs`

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
