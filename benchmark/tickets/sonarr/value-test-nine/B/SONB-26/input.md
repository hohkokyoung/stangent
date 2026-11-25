# Instructions

You get one **bug ticket**, a **failing test** that shows the bug (it was written and run before you started, and is
already committed on this branch), and the **code**: your current folder is a git worktree of the repo on its own
branch, `stangent/fix-<KEY>`. Usually you also get the files the file finder thinks the work starts in (a guess) and where
the ticket's value goes by the code graph (D458). With
`--context bundle` you get the whole ticket **bundle** instead (starting points, reference pages, FSD sections, impact).

Your job: **change the code so the failing test passes**, without breaking other tests, and say what you changed and why.

1. Read the ticket, the failing test and its failure. Read the code the test calls, and the code around it, until you
   know the cause. Fix the cause, not the symptom: a null check that hides bad data turns the test green and leaves the
   bug (code can't tell the two apart; a person reads your diff).
   **Follow the value (D458).** When your input has "Where the value goes", it lists the places the graph says the
   ticket's value may reach (what reads it, what those readers pass it to, where it leaves the app). Check each: the
   same fault often sits at a second place too, such as a host the validator now accepts but the code that builds the
   URL from it still breaks. On a feature, each place says which acceptance test shows it.
2. Edit only the repo's source in your current folder. **Never edit the failing test**, `.stangent/`, `.git/` or
   `stangent.yaml`: permission rules refuse it, and a changed test fails the check.
3. Build and run the failing test with the commands given; then run its whole test project. Hand in once the test
   passes and nothing else you can run started failing, or once you know you can't fix it here.
4. Keep the change small: change only the files the fix needs. Every file you edit must be one your plan names, or one
   the code graph says a planned file reaches (code checks this, and fails any other).

**Your plan (the output schema).** One entry per file you changed, giving:

- `file`: its path from your current folder.
- `point`: the method, property or type you changed, as declared in that file (`OrderService.Place`, or a graph id if
  the input gives one). Leave it out only for a file you created.
- `why`: exactly **one** reason, of one kind:
  - `ticket`: a sentence from the ticket, **copied word for word** (at least 4 words, or a whole line);
  - `fsd`: an FSD section's id from the bundle and a sentence from that section, word for word (bundle only);
  - `test`: a failing test's full name, such as the one you were given.

Code then checks, in order: every point is in the code graph at the base commit and every quote is word for word; the
files you changed are planned or in a planned file's reach; the repo's own linters (eslint, stylelint, prettier,
`dotnet format whitespace`, where it configures them) on the files you changed, failing only problems your change added,
so match the code around you; the build; the failing test passes and no other test in
its project newly fails; and the graph shows the test reaching a planned point. One retry, with the failures, if a
check fails.

If no fix is possible here (the cause is outside the repo, or the change can't be tested), make no edits and give
`gaveUp` with why, and an empty `changes`.

**If the test itself is wrong.** A failing test means the code is wrong, until shown otherwise: never bend correct code
to match a wrong test, and never edit the test. Example: the ticket says "GST is 20%", the code computes 20%, the test
expects 30%; the test is wrong. Only when the ticket (or, with the bundle, an FSD section) says what's right word for
word and the test expects something else: undo any edits you made, give an empty `changes`, no `gaveUp`, and
`testWrong` with the test's full name, the `line` in its file that's wrong (its assertion or expected value), `why`,
and the `quote` (`kind` `ticket`, or `fsd` with its `section`). Code checks the claim (no edits left, the test is the one
you were given, the line is in its file, the quote word for word) and stops the ticket for a person, who alone decides
and changes the test. A hard fix is not a wrong test: claim it only when the quote shows it.

# Output schema

```json
{
  "$schema": "http://json-schema.org/draft-07/schema#",
  "$id": "urn:stangent:schema:fixer-output:v1",
  "title": "What stangent-fixer returns (Phase 4, D343, D344)",
  "description": "The fixer's plan, given once its edits are made in the worktree: each change names where (a file and its graph point) and why (exactly one cited reason). Code fills each change's reach from the graph, checks every point and quote, then builds, runs the failing test and the rest of its target, and checks the test reaches a planned point (D350). `gaveUp` instead: no edits, and why. `testWrong` instead: no edits, and a claim that the test is wrong (D447).",
  "type": "object",
  "required": ["changes"],
  "additionalProperties": false,
  "properties": {
    "changes": {
      "type": "array",
      "maxItems": 20,
      "items": {
        "type": "object",
        "required": ["file", "why"],
        "additionalProperties": false,
        "properties": {
          "file": { "description": "The file changed, relative to the repo root (the worktree), forward slashes.", "type": "string", "minLength": 1 },
          "point": { "description": "The method, property or type changed, as the code graph names it at the base commit: a graph id, or a name like OrderService.Place declared in that file. Leave it out only for a file that is new.", "type": "string", "minLength": 1 },
          "why": {
            "description": "Exactly one cited reason (D344): the ticket's words quoted, an FSD section from the bundle with a quote from it, or a failing test's full name.",
            "type": "object",
            "required": ["kind"],
            "additionalProperties": false,
            "properties": {
              "kind": { "enum": ["ticket", "fsd", "test"] },
              "quote": { "description": "ticket and fsd: the words, copied word for word; at least 4 words or a whole line.", "type": "string", "minLength": 3, "maxLength": 600 },
              "section": { "description": "fsd: the section id as the bundle gives it.", "type": "string", "minLength": 1 },
              "test": { "description": "test: the test's full name (Namespace.Class.Method).", "type": "string", "minLength": 1 }
            }
          }
        }
      }
    },
    "testWrong": {
      "description": "D447 (c): no fix, because the test is wrong and the code right; give it with an empty `changes`, no gaveUp and no edits in the worktree. The test (the proof's, or one of the current slice's acceptance tests), the line in its file that's wrong, why, and what's right quoted word for word from the ticket or (with the bundle) an FSD section. Code checks the claim's form; it stops the ticket `test-disputed` for a person, who alone decides and changes the test.",
      "type": "object",
      "required": ["test", "line", "why", "kind", "quote"],
      "additionalProperties": false,
      "properties": {
        "test": { "description": "The test's full name (Namespace.Class.Method), as you were given it.", "type": "string", "minLength": 1 },
        "line": { "description": "The line in the test's file that's wrong (its assertion or expected value), from 1.", "type": "integer", "minimum": 1 },
        "why": { "description": "Why the test is wrong and the code right, in a sentence or two.", "type": "string", "minLength": 3, "maxLength": 1000 },
        "kind": { "description": "Where the quote is from.", "enum": ["ticket", "fsd"] },
        "quote": { "description": "What's right, copied word for word; at least 4 words or a whole line.", "type": "string", "minLength": 3, "maxLength": 600 },
        "section": { "description": "fsd: the section id as the bundle gives it.", "type": "string", "minLength": 1 }
      }
    },
    "gaveUp": { "description": "No fix was made: why, in a sentence or two (e.g. the fix is a colour, or is outside the repo).", "type": "string", "minLength": 3, "maxLength": 1000 },
    "notes": { "type": "string", "maxLength": 2000 }
  }
}
```

# The ticket: SONB-26

- **steps:** 1. Enable debug logs (Settings -> General -> Log Level -> Debug)
  2. Configure Sonarr to update file mtime using the local air date (Settings -> Media Management -> File Management -> Change File Date -> Local Air Date)
  3. Start the 'Refresh Series' task (System -> Tasks)
  4. Inspect debug logs (System -> Logs), see many files are supposedly having their mtime set from +offset to the local air date time
  5. Inspect mtime for any of those files and you'll see it's been set correctly (`stat --format='%y %n' <filename>`)
  6. Re-run task and see it all happen again
- **expected:** Files are only touched when mtimes require adjustment
- **actual:** Sonarr sees file mtime as +offset when configured to use and comparing against the local air date, causing the file to be updated (but with the same exact time). Plex sees the file as touched however which triggers a rescan, and this spread across my whole library has been driving me bonkers for the past 10 months which is when it seems this may have been introduced with https://github.com/Sonarr/Sonarr/pull/7232.
  
  The problem seems to be that `DiskProvider.FileGetLastWrite()` [returns the mtime in UTC](https://github.com/Sonarr/Sonarr/blob/6f1d461dad8eb146db739191d21390a34e3ba2bc/src/NzbDrone.Common/Disk/DiskProviderBase.cs#L64) but is compared against the _local_ air date (when configured as such). A comment on [line 86](https://github.com/Sonarr/Sonarr/blob/6f1d461dad8eb146db739191d21390a34e3ba2bc/src/NzbDrone.Core/MediaFiles/UpdateEpisodeFileService.cs#L86) suggests local time should be used, that just doesn't seem to be what's happening:
  
  ```
  ...
  2025-07-26 20:03:37.3|Debug|UpdateEpisodeFileService|Date of file [/data/tv/Sketch Comedy/Whose Line Is It Anyway (US) (1998)/Season 13/Whose Line is it Anyway (US) - S13E09 - Tony Cavalero.mkv] changed from '08/11/2017 02:00:00' to '08/10/2017 21:00:00'
  2025-07-26 20:03:37.3|Debug|UpdateEpisodeFileService|Date of file [/data/tv/Sketch Comedy/Whose Line Is It Anyway (US) (1998)/Season 13/Whose Line is it Anyway (US) - S13E10 - Jillian Michaels.mkv] changed from '08/18/2017 02:00:00' to '08/17/2017 21:00:00'
  2025-07-26 20:03:37.3|Debug|UpdateEpisodeFileService|Changed file date for 235 files of 235 in Whose Line Is It Anyway? (US)
  ```
  
  Maybe worth noting I'm running the linuxserver.io image on Unraid, but I confirmed the actual mtime on disk is set correctly and read incorrectly per the logs, and I confirmed that running the 'Refresh Series' task in Sonarr reproducibly causes my Plex server to lose it's mind and refresh TV content in the UI at a seizure-inducing rate as shown in this 40 second screen capture: [https://youtu.be/XT7RRYrSx38](https://youtu.be/XT7RRYrSx38)
- **version:** Sonarr: Sonarr 4.0.15.2941
- **environment:** ```markdown
  - OS: Unraid 7.1.4
  - Sonarr: Sonarr 4.0.15.2941
  - Docker Install: Yes
  - Using Reverse Proxy: No
  - Browser: 
  - Database:
  ```

## summary

````text
Local air date compared against UTC mtime causing updates every refresh
````

## description

````text
### Is there an existing issue for this?

- [x] I have searched the existing open and closed issues

### Current Behavior

Sonarr sees file mtime as +offset when configured to use and comparing against the local air date, causing the file to be updated (but with the same exact time). Plex sees the file as touched however which triggers a rescan, and this spread across my whole library has been driving me bonkers for the past 10 months which is when it seems this may have been introduced with https://github.com/Sonarr/Sonarr/pull/7232.

The problem seems to be that `DiskProvider.FileGetLastWrite()` [returns the mtime in UTC](https://github.com/Sonarr/Sonarr/blob/6f1d461dad8eb146db739191d21390a34e3ba2bc/src/NzbDrone.Common/Disk/DiskProviderBase.cs#L64) but is compared against the _local_ air date (when configured as such). A comment on [line 86](https://github.com/Sonarr/Sonarr/blob/6f1d461dad8eb146db739191d21390a34e3ba2bc/src/NzbDrone.Core/MediaFiles/UpdateEpisodeFileService.cs#L86) suggests local time should be used, that just doesn't seem to be what's happening:

```
...
2025-07-26 20:03:37.3|Debug|UpdateEpisodeFileService|Date of file [/data/tv/Sketch Comedy/Whose Line Is It Anyway (US) (1998)/Season 13/Whose Line is it Anyway (US) - S13E09 - Tony Cavalero.mkv] changed from '08/11/2017 02:00:00' to '08/10/2017 21:00:00'
2025-07-26 20:03:37.3|Debug|UpdateEpisodeFileService|Date of file [/data/tv/Sketch Comedy/Whose Line Is It Anyway (US) (1998)/Season 13/Whose Line is it Anyway (US) - S13E10 - Jillian Michaels.mkv] changed from '08/18/2017 02:00:00' to '08/17/2017 21:00:00'
2025-07-26 20:03:37.3|Debug|UpdateEpisodeFileService|Changed file date for 235 files of 235 in Whose Line Is It Anyway? (US)
```

Maybe worth noting I'm running the linuxserver.io image on Unraid, but I confirmed the actual mtime on disk is set correctly and read incorrectly per the logs, and I confirmed that running the 'Refresh Series' task in Sonarr reproducibly causes my Plex server to lose it's mind and refresh TV content in the UI at a seizure-inducing rate as shown in this 40 second screen capture: [https://youtu.be/XT7RRYrSx38](https://youtu.be/XT7RRYrSx38)

### Expected Behavior

Files are only touched when mtimes require adjustment

### Steps To Reproduce

1. Enable debug logs (Settings -> General -> Log Level -> Debug)
2. Configure Sonarr to update file mtime using the local air date (Settings -> Media Management -> File Management -> Change File Date -> Local Air Date)
3. Start the 'Refresh Series' task (System -> Tasks)
4. Inspect debug logs (System -> Logs), see many files are supposedly having their mtime set from +offset to the local air date time
5. Inspect mtime for any of those files and you'll see it's been set correctly (`stat --format='%y %n' <filename>`)
6. Re-run task and see it all happen again

### Environment

```markdown
- OS: Unraid 7.1.4
- Sonarr: Sonarr 4.0.15.2941
- Docker Install: Yes
- Using Reverse Proxy: No
- Browser: 
- Database:
```

### What branch are you running?

Main

### Trace Logs?

I'll limit logs to the first 10mb 😉

[sonarr.trace.2.txt](https://github.com/user-attachments/files/21454213/sonarr.trace.2.txt)

### Anything else?

_No response_
````

# Where the work likely starts

The file finder's guess from the ticket, not checked; the cause may be elsewhere.

- `src/NzbDrone.Core/MediaFiles/UpdateEpisodeFileService.cs`
- `src/NzbDrone.Common/Disk/DiskProviderBase.cs`

# The failing test

`NzbDrone.Core.Test.MediaFiles.UpdateEpisodeFileServiceFixture.should_not_touch_file_when_mtime_already_equals_local_air_date` in `src/NzbDrone.Core.Test/MediaFiles/UpdateEpisodeFileServiceFixture.cs`, committed on this branch before you started. **Don't edit it.**

```csharp
using System;
using System.Collections.Generic;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class UpdateEpisodeFileServiceFixture : CoreTest<UpdateEpisodeFileService>
    {
        [Test]
        public void should_not_touch_file_when_mtime_already_equals_local_air_date()
        {
            var series = new Series
            {
                Path = @"C:\Test\TV\Series".AsOsAgnostic(),
                AirTime = "21:00"
            };

            var episodeFile = new EpisodeFile { RelativePath = "Season 1\\file.mkv".AsOsAgnostic() };
            var episodes = new List<Episode> { new Episode { AirDate = "2017-08-10" } };

            Mocker.GetMock<IConfigService>()
                  .SetupGet(c => c.FileDate)
                  .Returns(FileDateType.LocalAirDate);

            // The file on disk already has the local air date as its mtime;
            // DiskProvider.FileGetLastWrite reports it in UTC.
            var localAirDate = DateTime.SpecifyKind(new DateTime(2017, 8, 10, 21, 0, 0), DateTimeKind.Local);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(c => c.FileGetLastWrite(It.IsAny<string>()))
                  .Returns(localAirDate.ToUniversalTime());

            Subject.ChangeFileDateForFile(episodeFile, series, episodes);

            Mocker.GetMock<IDiskProvider>().Verify(c => c.FileSetLastWriteTime(It.IsAny<string>(), It.IsAny<DateTime>()), Times.Never());
        }
    }
}
```

How it failed on the unchanged code:

````text
Moq.MockException : 
Expected invocation on the mock should never have been performed, but was 1 times: c => c.FileSetLastWriteTime(It.IsAny<string>(), It.IsAny<DateTime>())

Performed invocations:

   Mock<IDiskProvider:1> (c):

      IDiskProvider.FileGetLastWrite("/C/Test/TV/Series/Season 1/file.mkv")
      IDiskProvider.FileSetLastWriteTime("/C/Test/TV/Series/Season 1/file.mkv", 8/10/2017 9:00:00 PM)

````

# Where you work

Your current folder is the worktree: edit the repo's source there and nowhere else.

| what | command |
|---|---|
| build | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` |
| run tests | `dotnet test 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' …` |
| run tests | `dotnet test --project 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' …` |

# Your limits

- At most 30 turns and $1 for this call; stopping at the cap stops the ticket (D348).
- Edit only files in your current folder; never the failing test, `.stangent/`, `.git/` or `stangent.yaml`.
- Run only the commands above. Don't commit, push or open a pull request.
