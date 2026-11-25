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

# The ticket: SONB-20

- **steps:** no special steps required beyond enabling plex metadata
- **expected:** The plexmatch file should have a line with `Episode: SP04: Specials/Some.Show.S03E00.Christmas.Special.2025.1080p.HDTV.H264-GRP.mkv`
- **actual:** I noticed some odd entries for specials that Plex doesn't seem to be able to interpret no matter the settings. Specials seem to get marked with pattern that doesn't match anything documented by plex:
  
  ```
  Episode: S03E01: Season 3/Beyond Paradise S03E01 720p WEB H264-GRP.mkv
  [...]
  Episode: S03E06: Season 3/Some.Show.S03E06.1080p.iP.WEB-DL.AAC2.0.HFR.H.264-GRP.mkv
  Episode: SP[33104]Christmas Special 2025: Specials/Some.Show.S03E00.Christmas.Special.2025.1080p.HDTV.H264-GRP.mkv
  ```
  
  it looks like for specials we're using the internal sonarr episode ID for specials, which doesn't make too much sense. See also https://github.com/Sonarr/Sonarr/blob/5eb18fe274b26353304c8cdeaae9fba4fe9fedb4/src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs#L76. I'm also not sure where the `Christmas Special 2025` is coming from between the square bracket and the colon character.
  
  I use importing without renaming because I'd like to keep the original filenames, and relying on the plexmatch file to match in Plex. Which is why there's the odd S03E00 filename.
- **version:** Sonarr: 4.0.16.2944
- **environment:** ```markdown
  - OS: Ubuntu 24.04
  - Sonarr: 4.0.16.2944
  - Docker Install: yes
  - Using Reverse Proxy:  no
  - Browser: n/a
  - Database: 217
  ```

## summary

````text
Plex Metadata  doesn't work for Specials
````

## description

````text
### Is there an existing issue for this?

- [x] I have searched the existing open and closed issues

### Current Behavior

I noticed some odd entries for specials that Plex doesn't seem to be able to interpret no matter the settings. Specials seem to get marked with pattern that doesn't match anything documented by plex:

```
Episode: S03E01: Season 3/Beyond Paradise S03E01 720p WEB H264-GRP.mkv
[...]
Episode: S03E06: Season 3/Some.Show.S03E06.1080p.iP.WEB-DL.AAC2.0.HFR.H.264-GRP.mkv
Episode: SP[33104]Christmas Special 2025: Specials/Some.Show.S03E00.Christmas.Special.2025.1080p.HDTV.H264-GRP.mkv
```

it looks like for specials we're using the internal sonarr episode ID for specials, which doesn't make too much sense. See also https://github.com/Sonarr/Sonarr/blob/5eb18fe274b26353304c8cdeaae9fba4fe9fedb4/src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs#L76. I'm also not sure where the `Christmas Special 2025` is coming from between the square bracket and the colon character.

I use importing without renaming because I'd like to keep the original filenames, and relying on the plexmatch file to match in Plex. Which is why there's the odd S03E00 filename.

### Expected Behavior

The plexmatch file should have a line with `Episode: SP04: Specials/Some.Show.S03E00.Christmas.Special.2025.1080p.HDTV.H264-GRP.mkv`

### Steps To Reproduce

no special steps required beyond enabling plex metadata

### Environment

```markdown
- OS: Ubuntu 24.04
- Sonarr: 4.0.16.2944
- Docker Install: yes
- Using Reverse Proxy:  no
- Browser: n/a
- Database: 217
```

### What branch are you running?

Main

### Trace Logs?

n/a

### Anything else?

_No response_
````

# Where the work likely starts

The file finder's guess from the ticket, not checked; the cause may be elsewhere.

- `src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs`

# Where the value goes (D458)

From the data the starting points hold, forward: what reads it, what those readers call with it, up to 5 steps, stopping where it leaves the app. Every place after the start is 🟡 "may carry the value": the graph records calls, not which argument carries what. A change to how the value is handled may be needed at any of them, not only at the first.

| place | where | how it gets there | leaves the app here |
|---|---|---|---|
| ✅ V1 `PlexMetadata._episodeService` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs:14` | the data the starting point holds |  |
| ✅ V2 `PlexMetadata._mediaFileService` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs:15` | the data the starting point holds |  |
| ✅ V3 `ModelBase.Id` | `src/NzbDrone.Core/Datastore/ModelBase.cs:8` | the data the starting point holds | is stored in the column `AutoTagging.Id`; is stored in the column `Blocklist.Id`; is stored in the column `Commands.Id`; is stored in the column `Config.Id`; is stored in the column `CustomFilters.Id`; is stored in the column `CustomFormats.Id`; is stored in the column `DelayProfiles.Id`; is stored in the column `DownloadClientStatus.Id`; is stored in the column `DownloadClients.Id`; is stored in the column `DownloadHistory.Id`; is stored in the column `EpisodeFiles.Id`; is stored in the column `Episodes.Id`; is stored in the column `ExtraFiles.Id`; is stored in the column `History.Id`; is stored in the column `ImportListExclusions.Id`; is stored in the column `ImportListItems.Id`; is stored in the column `ImportListStatus.Id`; is stored in the column `ImportLists.Id`; is stored in the column `IndexerStatus.Id`; is stored in the column `Indexers.Id`; is stored in the column `Logs.Id`; is stored in the column `Metadata.Id`; is stored in the column `MetadataFiles.Id`; is stored in the column `NamingConfig.Id`; is stored in the column `NotificationStatus.Id`; is stored in the column `Notifications.Id`; is stored in the column `PendingReleases.Id`; is stored in the column `QualityDefinitions.Id`; is stored in the column `QualityProfiles.Id`; is stored in the column `ReleaseProfiles.Id`; is stored in the column `RemotePathMappings.Id`; is stored in the column `RootFolders.Id`; is stored in the column `SceneMappings.Id`; is stored in the column `ScheduledTasks.Id`; is stored in the column `Series.Id`; is stored in the column `SubtitleFiles.Id`; is stored in the column `Tags.Id`; is stored in the column `UpdateHistory.Id`; is stored in the column `Users.Id` |
| ✅ V4 `PlexMetadataSettings.EpisodeMappings` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadataSettings.cs:24` | the data the starting point holds |  |
| ✅ V5 `PlexMetadataSettings.SeriesPlexMatchFile` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadataSettings.cs:21` | the data the starting point holds |  |
| ✅ V6 `MetadataBase.Settings` | `src/NzbDrone.Core/Extras/Metadata/MetadataBase.cs:52` | the data the starting point holds |  |
| ✅ V7 `EpisodeFile.RelativePath` | `src/NzbDrone.Core/MediaFiles/EpisodeFile.cs:17` | the data the starting point holds | is stored in the column `EpisodeFiles.RelativePath` |
| ✅ V8 `EpisodeFile.SeasonNumber` | `src/NzbDrone.Core/MediaFiles/EpisodeFile.cs:16` | the data the starting point holds | is stored in the column `EpisodeFiles.SeasonNumber` |
| ✅ V9 `Episode.EpisodeFileId` | `src/NzbDrone.Core/Tv/Episode.cs:20` | the data the starting point holds | is stored in the column `Episodes.EpisodeFileId` |
| ✅ V10 `Episode.EpisodeNumber` | `src/NzbDrone.Core/Tv/Episode.cs:22` | the data the starting point holds | is stored in the column `Episodes.EpisodeNumber` |
| ✅ V11 `Series.ImdbId` | `src/NzbDrone.Core/Tv/Series.cs:27` | the data the starting point holds | is stored in the column `Series.ImdbId` |
| ✅ V12 `Series.Title` | `src/NzbDrone.Core/Tv/Series.cs:31` | the data the starting point holds | is stored in the column `Series.Title` |
| ✅ V13 `Series.TvdbId` | `src/NzbDrone.Core/Tv/Series.cs:24` | the data the starting point holds | is stored in the column `Series.TvdbId` |
| ✅ V14 `Series.Year` | `src/NzbDrone.Core/Tv/Series.cs:49` | the data the starting point holds | is stored in the column `Series.Year` |
| 🟡 V15 `PlexMetadata.ctor` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs:17` | reads `PlexMetadata._episodeService` (from V1) |  |
| 🟡 V16 `CommandController.StartCommand` | `src/Sonarr.Api.V3/Commands/CommandController.cs:51` | reads `ModelBase.Id` (from V3) | ❓ queues work through IManageCommandQueue.Push whose type is known only at runtime: command (`src/Sonarr.Api.V3/Commands/CommandController.cs:75`) |
| 🟡 V17 `CommandController.StartCommand` | `src/Sonarr.Api.V5/Commands/CommandController.cs:47` | reads `ModelBase.Id` (from V3) | ❓ queues work through IManageCommandQueue.Push whose type is known only at runtime: command (`src/Sonarr.Api.V5/Commands/CommandController.cs:76`) |
| 🟡 V18 `AutoTaggingService.AllDictionary` | `src/NzbDrone.Core/AutoTagging/AutoTaggingService.cs:41` | reads `ModelBase.Id` (from V3) | reads the table `AutoTagging` (the value may be in the query) |
| 🟡 V19 `BlocklistService.Block` | `src/NzbDrone.Core/Blocklisting/BlocklistService.cs:75` | reads `ModelBase.Id` (from V3) | saves to the table `Blocklist` |
| 🟡 V20 `CustomFormatService.AllDictionary` | `src/NzbDrone.Core/CustomFormats/CustomFormatService.cs:35` | reads `ModelBase.Id` (from V3) | reads the table `CustomFormats` (the value may be in the query) |
| 🟡 V21 `BasicRepository.ctor` | `src/NzbDrone.Core/Datastore/BasicRepository.cs:76` | reads `ModelBase.Id` (from V3) | ❓ reflection: Type.GetProperty (`src/NzbDrone.Core/Datastore/BasicRepository.cs:84`) |
| 🟡 V22 `DownloadHistoryService.Handle` | `src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:95` | reads `ModelBase.Id` (from V3) | saves to the table `DownloadHistory` |
| 🟡 V23 `PendingReleaseRepository.WithoutFallback` | `src/NzbDrone.Core/Download/Pending/PendingReleaseRepository.cs:32` | reads `ModelBase.Id` (from V3) | reads the table `PendingReleases` (the value may be in the query) |
| 🟡 V24 `PendingReleaseService.AddMany` | `src/NzbDrone.Core/Download/Pending/PendingReleaseService.cs:102` | reads `ModelBase.Id` (from V3) | saves to the table `PendingReleases` |
| 🟡 V25 `PendingReleaseService.Insert` | `src/NzbDrone.Core/Download/Pending/PendingReleaseService.cs:530` | reads `ModelBase.Id` (from V3) | saves to the table `PendingReleases` |

- 2091 more place(s) within 5 steps past the cap of 15 (where the value leaves the app is always listed): `stangent graph value <id>` lists them all.
- 34 place(s) one step past the last one walked, not listed.
- 40 call(s) to a member with more than 3 implementations: listed, not followed.
- 172 call(s) into code the graph doesn't hold (a library), not followed.
- 175 call(s) to a method taking no argument, left out: the value can't go in as one.

# The failing test

`NzbDrone.Core.Test.Extras.Metadata.Consumers.Plex.SeriesMetadataFixture.should_use_special_episode_number_in_plexmatch_for_specials` in `src/NzbDrone.Core.Test/Extras/Metadata/Consumers/Plex/SeriesMetadataFixture.cs`, committed on this branch before you started. **Don't edit it.**

```csharp
using System.Collections.Generic;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Extras.Metadata;
using NzbDrone.Core.Extras.Metadata.Consumers.Plex;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.Extras.Metadata.Consumers.Plex
{
    [TestFixture]
    public class SeriesMetadataFixture : CoreTest<PlexMetadata>
    {
        [Test]
        public void should_use_special_episode_number_in_plexmatch_for_specials()
        {
            var series = Builder<Series>.CreateNew()
                                        .With(s => s.Id = 1)
                                        .With(s => s.Path = "/tv/Some.Show")
                                        .Build();

            var episode = new Episode
            {
                Id = 33104,
                SeriesId = 1,
                SeasonNumber = 0,
                EpisodeNumber = 4,
                Title = "Christmas Special 2025",
                EpisodeFileId = 10
            };

            var episodeFile = new EpisodeFile
            {
                Id = 10,
                SeriesId = 1,
                SeasonNumber = 0,
                RelativePath = "Specials/Some.Show.S03E00.Christmas.Special.2025.1080p.HDTV.H264-GRP.mkv"
            };

            Subject.Definition = new MetadataDefinition
            {
                Settings = new PlexMetadataSettings
                {
                    SeriesPlexMatchFile = true,
                    EpisodeMappings = true
                }
            };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(1))
                  .Returns(new List<Episode> { episode });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesBySeries(1))
                  .Returns(new List<EpisodeFile> { episodeFile });

            var result = Subject.SeriesMetadata(series, SeriesMetadataReason.Scan);

            result.Contents.Should().Contain("Episode: SP04: Specials/Some.Show.S03E00.Christmas.Special.2025.1080p.HDTV.H264-GRP.mkv");
        }
    }
}
```

How it failed on the unchanged code:

````text
Expected string "Title: Title1
Year: 1
TvdbId: 1
ImdbId: ImdbId1
Episode: SP[33104]Christmas Special 2025: Specials/Some.Show.S03E00.Christmas.Special.2025.1080p.HDTV.H264-GRP.mkv
" to contain "Episode: SP04: Specials/Some.Show.S03E00.Christmas.Special.2025.1080p.HDTV.H264-GRP.mkv".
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
