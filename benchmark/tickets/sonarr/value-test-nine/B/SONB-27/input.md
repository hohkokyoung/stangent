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

# The ticket: SONB-27

- **steps:** 1. Trigger a download of an episode you already have in a format that wouldn't import automatically (webrip download when file is already webdl)
  2. Wait for it to finish downloading
  3. Go to activity and manually import it
  4. Get double notifications
- **expected:** Not getting double notifications.
- **actual:** I get double notifications when manually importing an item that is not automatically importing in the queue. (because it's not an upgrade for example)  
  I think this maybe only happens when it's also a manual download?
- **version:** Sonarr: 4.0.14.2939
- **environment:** ```markdown
  - OS: Unraid
  - Sonarr: 4.0.14.2939
  - Docker Install: Yes (Hotio)
  - Using Reverse Proxy: Irrelevant
  - Browser: Irrelevant
  - Database: Postgresql 14.18
  ```

## summary

````text
Double notifications triggered on manual import from activity
````

## description

````text
### Is there an existing issue for this?

- [x] I have searched the existing open and closed issues

### Current Behavior

I get double notifications when manually importing an item that is not automatically importing in the queue. (because it's not an upgrade for example)  
I think this maybe only happens when it's also a manual download?

### Expected Behavior

Not getting double notifications.

### Steps To Reproduce

1. Trigger a download of an episode you already have in a format that wouldn't import automatically (webrip download when file is already webdl)
2. Wait for it to finish downloading
3. Go to activity and manually import it
4. Get double notifications

### Environment

```markdown
- OS: Unraid
- Sonarr: 4.0.14.2939
- Docker Install: Yes (Hotio)
- Using Reverse Proxy: Irrelevant
- Browser: Irrelevant
- Database: Postgresql 14.18
```

### What branch are you running?

Main

### Trace Logs?

Trace logs from when the episode was imported:
[sonarr_double_notifications.txt](https://github.com/user-attachments/files/20748116/sonarr_double_notifications.txt)

### Anything else?

I assume this is the relevant part. It seems both `UntrackedDownloadCompletedEvent` and `DownloadCompletedEvent` trigger a notification.

```
2025-06-16 01:42:24.1|Trace|EventAggregator|Publishing UntrackedDownloadCompletedEvent
2025-06-16 01:42:24.1|Trace|EventAggregator|UntrackedDownloadCompletedEvent -> NotificationService
2025-06-16 01:42:24.1|Debug|NotificationService|No tags set for this notification.
2025-06-16 01:42:24.1|Debug|PlexServer|Scheduling library update for series 1127 Please Put Them On, Takamine-san
2025-06-16 01:42:24.1|Debug|NotificationService|Discord TV does not have any intersecting tags with Please Put Them On, Takamine-san. Notification will not be sent.
2025-06-16 01:42:24.1|Debug|NotificationService|No tags set for this notification.
2025-06-16 01:42:24.1|Debug|MediaBrowser|Scheduling library update for series 1127 Please Put Them On, Takamine-san
2025-06-16 01:42:24.1|Debug|NotificationService|Notification and series have one or more intersecting tags.
2025-06-16 01:42:24.1|Trace|HttpClient|Req: [POST] https://discord.com/api/webhooks/(removed)/(removed)
2025-06-16 01:42:24.1|Trace|ConfigService|Using default config value for 'proxyenabled' defaultValue:'False'
2025-06-16 01:42:24.4|Trace|HttpClient|Res: HTTP/2.0 [POST] https://discord.com/api/webhooks/(removed)/(removed): 204.NoContent (0 bytes) (312 ms)
2025-06-16 01:42:24.4|Trace|EventAggregator|UntrackedDownloadCompletedEvent <- NotificationService
2025-06-16 01:42:24.4|Trace|EventAggregator|Publishing DownloadCompletedEvent
2025-06-16 01:42:24.4|Trace|EventAggregator|DownloadCompletedEvent -> NotificationService
2025-06-16 01:42:24.4|Debug|NotificationService|No tags set for this notification.
2025-06-16 01:42:24.4|Debug|PlexServer|Scheduling library update for series 1127 Please Put Them On, Takamine-san
2025-06-16 01:42:24.5|Debug|NotificationService|Discord TV does not have any intersecting tags with Please Put Them On, Takamine-san. Notification will not be sent.
2025-06-16 01:42:24.5|Debug|NotificationService|No tags set for this notification.
2025-06-16 01:42:24.5|Debug|MediaBrowser|Scheduling library update for series 1127 Please Put Them On, Takamine-san
2025-06-16 01:42:24.5|Debug|NotificationService|Notification and series have one or more intersecting tags.
2025-06-16 01:42:24.5|Trace|HttpClient|Req: [POST] https://discord.com/api/webhooks/(removed)/(removed)
2025-06-16 01:42:24.5|Trace|ConfigService|Using default config value for 'proxyenabled' defaultValue:'False'
2025-06-16 01:42:24.7|Trace|HttpClient|Res: HTTP/2.0 [POST] https://discord.com/api/webhooks/(removed)/(removed): 204.NoContent (0 bytes) (235 ms)
2025-06-16 01:42:24.7|Trace|EventAggregator|DownloadCompletedEvent <- NotificationService
```
````

# Where the work likely starts

The file finder's guess from the ticket, not checked; the cause may be elsewhere.

- `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs`

# Where the value goes (D458)

From the data the starting points hold, forward: what reads it, what those readers call with it, up to 5 steps, stopping where it leaves the app. Every place after the start is 🟡 "may carry the value": the graph records calls, not which argument carries what. A change to how the value is handled may be needed at any of them, not only at the first.

| place | where | how it gets there | leaves the app here |
|---|---|---|---|
| ✅ V1 `ImportResult.Result` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/ImportResult.cs:13` | the data the starting point holds |  |
| ✅ V2 `ManuallyImportedFile.ImportResult` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManuallyImportedFile.cs:8` | the data the starting point holds |  |
| 🟡 V3 `CompletedDownloadService.Import` | `src/NzbDrone.Core/Download/CompletedDownloadService.cs:128` | reads `ImportResult.Result` (from V1) |  |
| 🟡 V4 `CompletedDownloadService.VerifyImport` | `src/NzbDrone.Core/Download/CompletedDownloadService.cs:200` | reads `ImportResult.Result` (from V1) |  |
| 🟡 V5 `RejectedImportService.Process` | `src/NzbDrone.Core/Download/RejectedImportService.cs:25` | reads `ImportResult.Result` (from V1) |  |
| 🟡 V6 `DownloadedEpisodesCommandService.Execute` | `src/NzbDrone.Core/MediaFiles/DownloadedEpisodesCommandService.cs:69` | reads `ImportResult.Result` (from V1) |  |
| 🟡 V7 `DownloadedEpisodesImportService.ProcessFolder` | `src/NzbDrone.Core/MediaFiles/DownloadedEpisodesImportService.cs:177` | reads `ImportResult.Result` (from V1) |  |
| 🟡 V8 `ManualImportService.Execute` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs:480` | reads `ImportResult.Result` (from V1) |  |
| 🟡 V9 `EnumerableExtensions.Empty` | `src/NzbDrone.Common/Extensions/IEnumerableExtensions.cs:91` | `CompletedDownloadService.Import` calls it with the value (a helper called from 96 places: not walked on) (from V3) |  |
| 🟡 V10 `CompletedDownloadService.SetImportItem` | `src/NzbDrone.Core/Download/CompletedDownloadService.cs:290` | `CompletedDownloadService.Import` calls it with the value (from V3) |  |
| 🟡 V11 `CompletedDownloadService.SetStateToImportBlocked` | `src/NzbDrone.Core/Download/CompletedDownloadService.cs:273` | `CompletedDownloadService.Import` calls it with the value (from V3) |  |
| 🟡 V12 `CompletedDownloadService.ValidatePath` | `src/NzbDrone.Core/Download/CompletedDownloadService.cs:295` | `CompletedDownloadService.Import` calls it with the value (from V3) |  |
| 🟡 V13 `TrackedDownload.Warn` | `src/NzbDrone.Core/Download/TrackedDownloads/TrackedDownload.cs:33` | `CompletedDownloadService.Import` calls it with the value (from V3) |  |
| 🟡 V14 `TrackedDownload.Warn` | `src/NzbDrone.Core/Download/TrackedDownloads/TrackedDownload.cs:27` | `CompletedDownloadService.Import` calls it with the value (from V3) |  |
| 🟡 V15 `TrackedDownloadStatusMessage.ctor` | `src/NzbDrone.Core/Download/TrackedDownloads/TrackedDownloadStatusMessage.cs:10` | `CompletedDownloadService.Import` calls it with the value (from V3) |  |
| 🟡 V16 `MediaFileService.GetFiles` | `src/NzbDrone.Core/MediaFiles/MediaFileService.cs:85` | `CompletedDownloadService.VerifyImport` calls it with the value (through `IMediaFileService.GetFiles`) (from V4) | reads the table `EpisodeFiles` (the value may be in the query) |
| 🟡 V17 `EpisodeService.GetEpisodes` | `src/NzbDrone.Core/Tv/EpisodeService.cs:68` | `CompletedDownloadService.VerifyImport` calls it with the value (through `IEpisodeService.GetEpisodes`) (from V4) | reads the table `Episodes` (the value may be in the query) |
| 🟡 V18 `DownloadHistoryService.Handle` | `src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:165` | handles the event `CompletedDownloadService.VerifyImport` publishes (from V4) | saves to the table `DownloadHistory` |
| 🟡 V19 `SeriesService.GetSeries` | `src/NzbDrone.Core/Tv/SeriesService.cs:62` | `ManualImportService.Execute` calls it with the value (through `ISeriesService.GetSeries`) (from V8) | reads the table `Series` (the value may be in the query) |
| 🟡 V20 `HistoryRepository.FindByDownloadId` | `src/NzbDrone.Core/History/HistoryRepository.cs:49` | `HistoryService.FindByDownloadId` calls it with the value (through `IHistoryRepository.FindByDownloadId`) (from `HistoryService.FindByDownloadId`, past the cap) | reads the table `History` (the value may be in the query) |
| 🟡 V21 `MediaFileService.Add` | `src/NzbDrone.Core/MediaFiles/MediaFileService.cs:43` | `ImportApprovedEpisodes.Import` calls it with the value (through `IMediaFileService.Add`) (from `ImportApprovedEpisodes.Import`, past the cap) | saves to the table `EpisodeFiles` |
| 🟡 V22 `MediaFileService.Delete` | `src/NzbDrone.Core/MediaFiles/MediaFileService.cs:60` | `ImportApprovedEpisodes.Import` calls it with the value (through `IMediaFileService.Delete`) (from `ImportApprovedEpisodes.Import`, past the cap) | saves to the table `EpisodeFiles` |
| 🟡 V23 `CommandQueueManager.Push` | `src/NzbDrone.Core/Messaging/Commands/CommandQueueManager.cs:101` | `ImportApprovedEpisodes.Import` calls it with the value (through `IManageCommandQueue.Push`) (from `ImportApprovedEpisodes.Import`, past the cap) | saves to the table `Commands` |
| 🟡 V24 `DownloadHistoryService.Handle` | `src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:124` | handles the event `ImportApprovedEpisodes.Import` publishes (from `ImportApprovedEpisodes.Import`, past the cap) | saves to the table `DownloadHistory` |
| 🟡 V25 `HistoryService.Handle` | `src/NzbDrone.Core/History/HistoryService.cs:190` | handles the event `ImportApprovedEpisodes.Import` publishes (from `ImportApprovedEpisodes.Import`, past the cap) | saves to the table `History` |

- 258 more place(s) within 5 steps past the cap of 15 (where the value leaves the app is always listed): `stangent graph value <id>` lists them all.
- 53 place(s) one step past the last one walked, not listed.
- 5 call(s) to a member with more than 3 implementations: listed, not followed.
- 9 call(s) into code the graph doesn't hold (a library), not followed.
- 26 call(s) to a method taking no argument, left out: the value can't go in as one.

# The failing test

`NzbDrone.Core.Test.MediaFiles.EpisodeImport.Manual.ManualImportServiceFixture.should_not_publish_untracked_completed_event_when_manually_importing_tracked_download` in `src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Manual/ManualImportServiceFixture.cs`, committed on this branch before you started. **Don't edit it.**

```csharp
using System.Collections.Generic;
using FizzWare.NBuilder;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.EpisodeImport;
using NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation;
using NzbDrone.Core.MediaFiles.EpisodeImport.Manual;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.EpisodeImport.Manual
{
    [TestFixture]
    public class ManualImportServiceFixture : CoreTest<ManualImportService>
    {
        [Test]
        public void should_not_publish_untracked_completed_event_when_manually_importing_tracked_download()
        {
            var series = Builder<Series>.CreateNew()
                                        .With(s => s.Path = @"C:\Test\TV\Series Title".AsOsAgnostic())
                                        .Build();

            var episode = Builder<Episode>.CreateNew()
                                          .With(e => e.SeriesId = series.Id)
                                          .Build();

            var episodeFile = Builder<EpisodeFile>.CreateNew()
                                                  .With(f => f.SeriesId = series.Id)
                                                  .With(f => f.SeasonNumber = 1)
                                                  .Build();

            var downloadItem = new DownloadClientItem
            {
                DownloadId = "abc123",
                OutputPath = new OsPath(@"C:\Test\Downloads\Series.Title.S01E01".AsOsAgnostic())
            };

            var trackedDownload = new TrackedDownload
            {
                DownloadItem = downloadItem,
                ImportItem = downloadItem,
                RemoteEpisode = new RemoteEpisode
                {
                    Episodes = new List<Episode> { episode }
                }
            };

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetSeries(series.Id))
                  .Returns(series);

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodes(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<Episode> { episode });

            Mocker.GetMock<ITrackedDownloadService>()
                  .Setup(s => s.Find("abc123"))
                  .Returns(trackedDownload);

            Mocker.GetMock<IAggregationService>()
                  .Setup(s => s.Augment(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>()))
                  .Returns<LocalEpisode, DownloadClientItem>((l, d) => l);

            Mocker.GetMock<IImportApprovedEpisodes>()
                  .Setup(s => s.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()))
                  .Returns<List<ImportDecision>, bool, DownloadClientItem, ImportMode>((decisions, _, _, _) =>
                      new List<ImportResult> { new ImportResult(decisions[0], episodeFile) });

            var command = new ManualImportCommand
            {
                ImportMode = ImportMode.Auto,
                Files = new List<ManualImportFile>
                {
                    new ManualImportFile
                    {
                        Path = @"C:\Test\Downloads\Series.Title.S01E01\file.mkv".AsOsAgnostic(),
                        SeriesId = series.Id,
                        EpisodeIds = new List<int> { episode.Id },
                        Quality = new QualityModel(Quality.WEBRip1080p),
                        Languages = new List<Language> { Language.English },
                        DownloadId = "abc123"
                    }
                }
            };

            Subject.Execute(command);

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<DownloadCompletedEvent>()), Times.Once());

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<UntrackedDownloadCompletedEvent>()), Times.Never());
        }
    }
}
```

How it failed on the unchanged code:

````text
Moq.MockException : 
Expected invocation on the mock should never have been performed, but was 1 times: v => v.PublishEvent<UntrackedDownloadCompletedEvent>(It.IsAny<UntrackedDownloadCompletedEvent>())

Performed invocations:

   Mock<IEventAggregator:1> (v):

      IEventAggregator.PublishEvent<UntrackedDownloadCompletedEvent>(UntrackedDownloadCompletedEvent)
      IEventAggregator.PublishEvent<DownloadCompletedEvent>(DownloadCompletedEvent)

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
