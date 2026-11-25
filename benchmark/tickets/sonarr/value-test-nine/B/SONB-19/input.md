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

# The ticket: SONB-19

- **steps:** 1. Run PMS on Windows
  2. Mount a network share on S:\\ with TV shows
  3. Add S:\\ as a TV show library to Plex
  4. Connect PMS to Sonarr under Connections and check 'Update library' on episode import
  5. Observe TV show being removed from Plex library after partial scan initiated by Sonarr
  6. TV shows reappears when performing manual library scan from Plex
- **expected:** Sonarr provides the right path to Plex (single backslash, instead of double)
  
  `&path=S%3A%5C<TV show>`
- **actual:** In Sonarr I have added Plex Media Server (PMS) as a connection to perform a Plex library update after Sonarr has succesfully imported a new episode. PMS runs on a Windows server that uses mounted network shares on a NAS for its libraries. For example, all TV-shows are on S:, which points to `\\<internal IP>\TVshows`.
  
  I noticed that sometimes when Plex performs a partial library scan fired by Sonarr, that the TV-show would disappear entirely, until I perform a manual scan again. The root cause is found in the Plex log:
  
  `Feb 10, 2026 03:16:16.358 [18552] INFO - Part rename detected [S:\<tv show>\<season>\<filename>.mkv] was renamed [S:\\<tv show>\<season>\<filename>.mkv]`
  
  Notice the double backslash. I posted this behaviour to the Plex forums, where they advised that this is probably caused by Sonarr, so I enabled Trace logging to see if that is true. It does seem that Sonarr is the culprit:
  
  ```
  2026-02-16 13:30:04.2|Debug|PlexServer|Performing library update for 1 series
  2026-02-16 13:30:04.2|Debug|PlexServerService|Sending Update Request to Plex Server
  2026-02-16 13:30:04.2|Debug|PlexServerService|Getting version from Plex host: <plex server>
  2026-02-16 13:30:04.2|Debug|PlexServerProxy|Url: <plex server>/identity?X-Plex-Client-Identifier=(removed)&X-Plex-Product=Sonarr&X-Plex-Platform=Windows&X-Plex-Platform-Version=7&X-Plex-Device-Name=Sonarr&X-Plex-Version=4.0.16.2944&X-Plex-Token=(removed)
  2026-02-16 13:30:04.3|Debug|PlexServerService|Getting sections from Plex host: <plex server>
  2026-02-16 13:30:04.3|Debug|PlexServerProxy|Url: <plex server>/library/sections?X-Plex-Client-Identifier=(removed)&X-Plex-Product=Sonarr&X-Plex-Platform=Windows&X-Plex-Platform-Version=7&X-Plex-Device-Name=Sonarr&X-Plex-Version=4.0.16.2944&X-Plex-Token=(removed)
  2026-02-16 13:30:04.3|Debug|PlexServerService|Unable to find matching section location, updating all TV sections
  2026-02-16 13:30:04.3|Debug|PlexServerService|Updating section location, S:\
  2026-02-16 13:30:04.3|Debug|PlexServerProxy|Url: <plex server>/library/sections/2/refresh?X-Plex-Client-Identifier=(removed)&X-Plex-Product=Sonarr&X-Plex-Platform=Windows&X-Plex-Platform-Version=7&X-Plex-Device-Name=Sonarr&X-Plex-Version=4.0.16.2944&X-Plex-Token=(removed)&path=S%3A%5C%5C<TV show>
  2026-02-16 13:30:04.3|Debug|PlexServerService|Finished sending Update Request to Plex Server (took 93 ms)
  ```
  
  Sonarr seems to be providing two backslashes to Plex:
  `&path=S%3A%5C%5C<TV show>`
- **version:** Sonarr: 4.0.16.2944
- **environment:** ```markdown
  - OS: Synology DSM, Plex running on Windows 11
  - Sonarr: 4.0.16.2944
  - Docker Install: Yes
  - Using Reverse Proxy: No 
  - Browser: N/A
  - Database: Sqlite 3.49.2
  ```

## summary

````text
PMS library update sometimes causes TV show removal
````

## description

````text
### Is there an existing issue for this?

- [x] I have searched the existing open and closed issues

### Current Behavior

In Sonarr I have added Plex Media Server (PMS) as a connection to perform a Plex library update after Sonarr has succesfully imported a new episode. PMS runs on a Windows server that uses mounted network shares on a NAS for its libraries. For example, all TV-shows are on S:, which points to `\\<internal IP>\TVshows`.

I noticed that sometimes when Plex performs a partial library scan fired by Sonarr, that the TV-show would disappear entirely, until I perform a manual scan again. The root cause is found in the Plex log:

`Feb 10, 2026 03:16:16.358 [18552] INFO - Part rename detected [S:\<tv show>\<season>\<filename>.mkv] was renamed [S:\\<tv show>\<season>\<filename>.mkv]`

Notice the double backslash. I posted this behaviour to the Plex forums, where they advised that this is probably caused by Sonarr, so I enabled Trace logging to see if that is true. It does seem that Sonarr is the culprit:

```
2026-02-16 13:30:04.2|Debug|PlexServer|Performing library update for 1 series
2026-02-16 13:30:04.2|Debug|PlexServerService|Sending Update Request to Plex Server
2026-02-16 13:30:04.2|Debug|PlexServerService|Getting version from Plex host: <plex server>
2026-02-16 13:30:04.2|Debug|PlexServerProxy|Url: <plex server>/identity?X-Plex-Client-Identifier=(removed)&X-Plex-Product=Sonarr&X-Plex-Platform=Windows&X-Plex-Platform-Version=7&X-Plex-Device-Name=Sonarr&X-Plex-Version=4.0.16.2944&X-Plex-Token=(removed)
2026-02-16 13:30:04.3|Debug|PlexServerService|Getting sections from Plex host: <plex server>
2026-02-16 13:30:04.3|Debug|PlexServerProxy|Url: <plex server>/library/sections?X-Plex-Client-Identifier=(removed)&X-Plex-Product=Sonarr&X-Plex-Platform=Windows&X-Plex-Platform-Version=7&X-Plex-Device-Name=Sonarr&X-Plex-Version=4.0.16.2944&X-Plex-Token=(removed)
2026-02-16 13:30:04.3|Debug|PlexServerService|Unable to find matching section location, updating all TV sections
2026-02-16 13:30:04.3|Debug|PlexServerService|Updating section location, S:\
2026-02-16 13:30:04.3|Debug|PlexServerProxy|Url: <plex server>/library/sections/2/refresh?X-Plex-Client-Identifier=(removed)&X-Plex-Product=Sonarr&X-Plex-Platform=Windows&X-Plex-Platform-Version=7&X-Plex-Device-Name=Sonarr&X-Plex-Version=4.0.16.2944&X-Plex-Token=(removed)&path=S%3A%5C%5C<TV show>
2026-02-16 13:30:04.3|Debug|PlexServerService|Finished sending Update Request to Plex Server (took 93 ms)
```

Sonarr seems to be providing two backslashes to Plex:
`&path=S%3A%5C%5C<TV show>`

### Expected Behavior

Sonarr provides the right path to Plex (single backslash, instead of double)

`&path=S%3A%5C<TV show>`

### Steps To Reproduce

1. Run PMS on Windows
2. Mount a network share on S:\\ with TV shows
3. Add S:\\ as a TV show library to Plex
4. Connect PMS to Sonarr under Connections and check 'Update library' on episode import
5. Observe TV show being removed from Plex library after partial scan initiated by Sonarr
6. TV shows reappears when performing manual library scan from Plex

### Environment

```markdown
- OS: Synology DSM, Plex running on Windows 11
- Sonarr: 4.0.16.2944
- Docker Install: Yes
- Using Reverse Proxy: No 
- Browser: N/A
- Database: Sqlite 3.49.2
```

### What branch are you running?

Main

### Trace Logs?

See above.

### Anything else?

Plex has intro detection, credits detected and voice activity data features, so when the entire show is removed it has to perform all these actions again for all episodes. For large shows this can be a major issue.
````

## comment 10009

````text
_mynameisbogdan wrote:_

It's necessary to enable trace logs, reproduce the issue and then share the logs containing the detailed issue.

Redacting the filename in `Part rename detected` might hide a possible issue too, so leave them redacted unless it's sensitive data.
````

## comment 10010

````text
_TommiieeSV wrote:_

Understood, do you only need Sonarr trace or also Plex logging?
````

## comment 10011

````text
_mynameisbogdan wrote:_

Just Sonarr initially, we'll see if that's enough after we'll inspect them.
````

## comment 10012

````text
_TommiieeSV wrote:_

OK, I'll gather new trace logs. It'll probably take me some time because every time this happens Plex starts to analyze all seasons again which can take hours to days and I prefer to have Plex quiet when performing these tests. I'll report back and provide trace logs.
````

# Where the work likely starts

The file finder's guess from the ticket, not checked; the cause may be elsewhere.

- `src/NzbDrone.Core/Notifications/Plex/Server/PlexServerService.cs`

# Where the value goes (D458)

From the data the starting points hold, forward: what reads it, what those readers call with it, up to 5 steps, stopping where it leaves the app. Every place after the start is 🟡 "may carry the value": the graph records calls, not which argument carries what. A change to how the value is handled may be needed at any of them, not only at the first.

| place | where | how it gets there | leaves the app here |
|---|---|---|---|
| ✅ V1 `PlexSectionLocation.Path` | `src/NzbDrone.Core/Notifications/Plex/Server/PlexSection.cs:9` | the data the starting point holds |  |
| 🟡 V2 `PlexServerService.UpdateSectionPath` | `src/NzbDrone.Core/Notifications/Plex/Server/PlexServerService.cs:139` | reads `PlexSectionLocation.Path` (from V1) |  |
| 🟡 V3 `PlexServerService.UpdateSections` | `src/NzbDrone.Core/Notifications/Plex/Server/PlexServerService.cs:98` | reads `PlexSectionLocation.Path` (from V1) |  |
| 🟡 V4 `PlexServerProxy.Update` | `src/NzbDrone.Core/Notifications/Plex/Server/PlexServerProxy.cs:63` | `PlexServerService.UpdateSectionPath` calls it with the value (through `IPlexServerProxy.Update`) (from V2) |  |
| 🟡 V5 `OsPath.ctor` | `src/NzbDrone.Common/Disk/OsPath.cs:15` | `PlexServerService.UpdateSections` calls it with the value (a helper called from 112 places: not walked on) (from V3) |  |
| 🟡 V6 `PathExtensions.GetRelativePath` | `src/NzbDrone.Common/Extensions/PathExtensions.cs:85` | `PlexServerService.UpdateSections` calls it with the value (from V3) |  |
| 🟡 V7 `PathExtensions.PathEquals` | `src/NzbDrone.Common/Extensions/PathExtensions.cs:55` | `PlexServerService.UpdateSections` calls it with the value (from V3) |  |
| 🟡 V8 `StringExtensions.IsNotNullOrWhiteSpace` | `src/NzbDrone.Common/Extensions/StringExtensions.cs:107` | `PlexServerService.UpdateSections` calls it with the value (a helper called from 262 places: not walked on) (from V3) |  |
| 🟡 V9 `RootFolderService.GetBestRootFolderPath` | `src/NzbDrone.Core/RootFolders/RootFolderService.cs:195` | `PlexServerService.UpdateSections` calls it with the value (through `IRootFolderService.GetBestRootFolderPath`) (from V3) |  |
| 🟡 V10 `PlexServerService.UpdateLibrary` | `src/NzbDrone.Core/Notifications/Plex/Server/PlexServerService.cs:47` | calls `PlexServerService.UpdateSections`, and gets what it returns (from V3) |  |
| 🟡 V11 `HttpRequestBuilder.AddQueryParam` | `src/NzbDrone.Common/Http/HttpRequestBuilder.cs:306` | `PlexServerProxy.Update` calls it with the value (a helper called from 70 places: not walked on) (from V4) |  |
| 🟡 V12 `PlexServerProxy.BuildRequest` | `src/NzbDrone.Core/Notifications/Plex/Server/PlexServerProxy.cs:93` | `PlexServerProxy.Update` calls it with the value (from V4) |  |
| 🟡 V13 `PlexServerProxy.CheckForError` | `src/NzbDrone.Core/Notifications/Plex/Server/PlexServerProxy.cs:151` | `PlexServerProxy.Update` calls it with the value (from V4) |  |
| 🟡 V14 `PlexServerProxy.ProcessRequest` | `src/NzbDrone.Core/Notifications/Plex/Server/PlexServerProxy.cs:117` | `PlexServerProxy.Update` calls it with the value (from V4) | ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Notifications/Plex/Server/PlexServerProxy.cs:127`) |
| 🟡 V15 `NotParentException.ctor` | `src/NzbDrone.Common/Disk/NotParentException.cs:7` | `PathExtensions.GetRelativePath` calls it with the value (from V6) |  |

- 24 more place(s) within 5 steps past the cap of 15 (where the value leaves the app is always listed): `stangent graph value <id>` lists them all.
- 3 place(s) one step past the last one walked, not listed.
- 4 call(s) to a method taking no argument, left out: the value can't go in as one.

# The failing test

`NzbDrone.Core.Test.NotificationTests.PlexServerServiceFixture.should_not_double_backslash_when_section_location_is_drive_root` in `src/NzbDrone.Core.Test/NotificationTests/PlexServerServiceFixture.cs`, committed on this branch before you started. **Don't edit it.**

```csharp
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Notifications.Plex.Server;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.NotificationTests
{
    [TestFixture]
    public class PlexServerServiceFixture : CoreTest<PlexServerService>
    {
        [Test]
        public void should_not_double_backslash_when_section_location_is_drive_root()
        {
            var settings = new PlexServerSettings { Host = "plex", Port = 32400 };
            var series = new Series { Path = @"S:\Show" };

            Mocker.GetMock<IRootFolderService>()
                  .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>()))
                  .Returns(@"S:\");

            Mocker.GetMock<IPlexServerProxy>()
                  .Setup(s => s.Version(It.IsAny<PlexServerSettings>()))
                  .Returns("1.40.0.7998-abcdef");

            var section = new PlexSection { Id = 2 };
            section.Locations.Add(new PlexSectionLocation { Id = 1, Path = @"S:\" });

            Mocker.GetMock<IPlexServerProxy>()
                  .Setup(s => s.GetTvSections(It.IsAny<PlexServerSettings>()))
                  .Returns(new List<PlexSection> { section });

            string sentPath = null;

            Mocker.GetMock<IPlexServerProxy>()
                  .Setup(s => s.Update(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<PlexServerSettings>()))
                  .Callback<int, string, PlexServerSettings>((id, path, s) => sentPath = path);

            Subject.UpdateLibrary(series, settings);

            sentPath.Should().Be(@"S:\Show");
        }
    }
}
```

How it failed on the unchanged code:

````text
Expected string to be "S:\Show" with a length of 7, but "S:\\Show" has a length of 8, differs near "\Sh" (index 3).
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
