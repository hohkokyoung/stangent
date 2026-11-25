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

# The ticket: SONB-24

- **steps:** _not given_
- **expected:** Notification is sent successfully
  
  **Proposal:** in the event when Episode cannot be determined, fall back to `path` or a placeholder
- **actual:** **Given** a downloaded episode that cannot be automatically imported due to "Invalid season or episode"
  **When** `ManualInteractionRequiredEvent` is emitted for notification(s) to be sent
  **Then** notification fails to be sent
  **And** an error is logged
  
  Error:
  
  ```log
  [Error] EventAggregator: NotificationService failed while processing [ManualInteractionRequiredEvent]
  
  [v4.0.15.2940] System.InvalidOperationException: Sequence contains no elements
     at System.Linq.ThrowHelper.ThrowNoElementsException()
     at System.Linq.Enumerable.First[TSource](IEnumerable`1 source)
     at NzbDrone.Core.Notifications.NotificationService.GetMessage(Series series, List`1 episodes, QualityModel quality) in ./Sonarr.Core/Notifications/NotificationService.cs:line 68
     at NzbDrone.Core.Notifications.NotificationService.Handle(ManualInteractionRequiredEvent message) in ./Sonarr.Core/Notifications/NotificationService.cs:line 345
  ```
  
  notification for "Manual Interaction
- **version:** Sonarr: 4.0.15.2940
- **environment:** ```markdown
  - OS: Docker
  - Sonarr: 4.0.15.2940
  - Docker Install: Yes
  - Using Reverse Proxy: Yes
  - Browser: N/A
  - Database: Sqlite 3.49.2
  ```

## summary

````text
NotificationService fails processing ManualInteractionRequiredEvent when Episode cannot be determined
````

## description

````text
### Is there an existing issue for this?

- [x] I have searched the existing open and closed issues

### Current Behavior

**Given** a downloaded episode that cannot be automatically imported due to "Invalid season or episode"
**When** `ManualInteractionRequiredEvent` is emitted for notification(s) to be sent
**Then** notification fails to be sent
**And** an error is logged

Error:

```log
[Error] EventAggregator: NotificationService failed while processing [ManualInteractionRequiredEvent]

[v4.0.15.2940] System.InvalidOperationException: Sequence contains no elements
   at System.Linq.ThrowHelper.ThrowNoElementsException()
   at System.Linq.Enumerable.First[TSource](IEnumerable`1 source)
   at NzbDrone.Core.Notifications.NotificationService.GetMessage(Series series, List`1 episodes, QualityModel quality) in ./Sonarr.Core/Notifications/NotificationService.cs:line 68
   at NzbDrone.Core.Notifications.NotificationService.Handle(ManualInteractionRequiredEvent message) in ./Sonarr.Core/Notifications/NotificationService.cs:line 345
```

notification for "Manual Interaction

### Expected Behavior

Notification is sent successfully

**Proposal:** in the event when Episode cannot be determined, fall back to `path` or a placeholder

### Steps To Reproduce

_No response_

### Environment

```markdown
- OS: Docker
- Sonarr: 4.0.15.2940
- Docker Install: Yes
- Using Reverse Proxy: Yes
- Browser: N/A
- Database: Sqlite 3.49.2
```

### What branch are you running?

Main

### Trace Logs?

<details>  
  <summary>Relevant trace log snippet</summary>

```log
  2025-10-03 22:12:15.2|Debug|VideoFileInfoReader|Getting media info from /downloads/tv-sonarr/Formula1.2025.Round18.Singapore.FP1.SKY.F1TV.WEB-DL.1080p.h264.English-MWR/Formula1.2025.Round18.Singapore.FP1.SKY.F1TV.WEB-DL.1080p.h264.English-MWR.mkv
  2025-10-03 22:12:15.3|Debug|Parser|Parsing string 'Formula1.2025.Round18.Singapore.FP1.SKY.F1TV.WEB-DL.1080p.h264.English-MWR'
  2025-10-03 22:12:15.3|Trace|Parser|^(?<title>.+?)?(?:(?:[-_. ](?<![()\[!]))*(?<!\d{1,2}-)(?<season>(?<!\d+|\(|\[|e|x)\d{2})(?<episode>(?<!e|x)(?:[1-9][0-9]|[0][1-9])(?!p|i|\d+|\)|\]|\W\d+|\W(?:e|ep|x)\d+)))+([-_. ]+|$)(?!\\)
  2025-10-03 22:12:15.3|Debug|Parser|Episode Parsed. Formula1 - S20E25 
  2025-10-03 22:12:15.3|Debug|Parser|Languages parsed: English
  2025-10-03 22:12:15.3|Debug|QualityParser|Trying to parse quality for 'Formula1.2025.Round18.Singapore.FP1.SKY.F1TV.WEB-DL.1080p.h264.English-MWR'
  2025-10-03 22:12:15.3|Debug|Parser|Quality parsed: WEBDL-1080p v1
  2025-10-03 22:12:15.3|Debug|Parser|Release Group parsed: MWR
  2025-10-03 22:12:15.3|Debug|Parser|Parsing string 'Formula1.2025.Round18.Singapore.FP1.SKY.F1TV.WEB-DL.1080p.h264.English-MWR'
  2025-10-03 22:12:15.3|Debug|SceneMappingService|Found scene mapping for: Formula1. TVDB ID for mapping: 387219
  2025-10-03 22:12:15.3|Debug|ParsingService|Unable to find Formula1 - S20E25 WEBDL-1080p v1
  2025-10-03 22:12:15.3|Trace|AggregateLanguage|Considering Languages English (Filename) from FileName
  2025-10-03 22:12:15.3|Trace|AggregateLanguage|Considering Languages English (DownloadClientItem) from DownloadClientItem
  2025-10-03 22:12:15.3|Trace|AggregateLanguage|Considering Languages English (MediaInfo) from MediaInfo
  2025-10-03 22:12:15.3|Debug|AggregateLanguage|Selected languages: English
  2025-10-03 22:12:15.3|Trace|AggregateQuality|Considering Source Web (Tag) Resolution 1080 (Tag) Revision v1 from FileName
  2025-10-03 22:12:15.3|Trace|AggregateQuality|Considering Source Web (Tag) Resolution 1080 (Tag) Revision v1 from DownloadClientItem
  2025-10-03 22:12:15.3|Trace|AugmentQualityFromMediaInfo|Resolution 1920x1080 considered 1080p
  2025-10-03 22:12:15.3|Trace|AggregateQuality|Considering Source Unknown (Default) Resolution 1080 (MediaInfo) Revision  from MediaInfo
  2025-10-03 22:12:15.3|Trace|AggregateQuality|Selected Source Web (Tag) Resolution 1080 (MediaInfo) Revision v1
  2025-10-03 22:12:15.3|Debug|AggregateQuality|Using quality: WEBDL-1080p v1
  2025-10-03 22:12:15.3|Debug|ImportDecisionMaker|File rejected for the following reasons: [Permanent] Invalid season or episode
  2025-10-03 22:12:15.3|Trace|TrackedDownloadAlreadyImported|Checking if all episodes for 'Formula1.2025.Round18.Singapore.FP1.SKY.F1TV.WEB-DL.1080p.h264.English-MWR' have been imported
  2025-10-03 22:12:15.3|Trace|TrackedDownloadAlreadyImported|No history for Formula1.2025.Round18.Singapore.FP1.SKY.F1TV.WEB-DL.1080p.h264.English-MWR
  2025-10-03 22:12:15.3|Debug|CompletedDownloadService|Not all episodes have been imported for the release 'Formula1.2025.Round18.Singapore.FP1.SKY.F1TV.WEB-DL.1080p.h264.English-MWR'
  2025-10-03 22:12:15.3|Trace|EventAggregator|Publishing DownloadsProcessedEvent
  2025-10-03 22:12:15.3|Trace|EventAggregator|DownloadsProcessedEvent -> ExtraService
  2025-10-03 22:12:15.3|Trace|EventAggregator|DownloadsProcessedEvent <- ExtraService
  2025-10-03 22:12:15.3|Trace|EventAggregator|DownloadsProcessedEvent -> DownloadMonitoringService
  2025-10-03 22:12:15.3|Trace|EventAggregator|Publishing TrackedDownloadRefreshedEvent
  2025-10-03 22:12:15.3|Trace|EventAggregator|TrackedDownloadRefreshedEvent -> QueueService
  2025-10-03 22:12:15.3|Trace|EventAggregator|Publishing QueueUpdatedEvent
  2025-10-03 22:12:15.3|Trace|EventAggregator|QueueUpdatedEvent -> QueueController
  2025-10-03 22:12:15.3|Trace|EventAggregator|QueueUpdatedEvent <- QueueController
  2025-10-03 22:12:15.3|Trace|EventAggregator|QueueUpdatedEvent -> QueueDetailsController
  2025-10-03 22:12:15.3|Trace|EventAggregator|QueueUpdatedEvent <- QueueDetailsController
  2025-10-03 22:12:15.3|Trace|EventAggregator|QueueUpdatedEvent -> QueueStatusController
  2025-10-03 22:12:15.3|Trace|EventAggregator|QueueUpdatedEvent <- QueueStatusController
  2025-10-03 22:12:15.3|Trace|EventAggregator|TrackedDownloadRefreshedEvent <- QueueService
  2025-10-03 22:12:15.3|Trace|EventAggregator|DownloadsProcessedEvent <- DownloadMonitoringService
  2025-10-03 22:12:15.3|Trace|CommandQueueManager|Updating command status
  2025-10-03 22:12:15.3|Trace|EventAggregator|DownloadsProcessedEvent ~> NotificationService
  2025-10-03 22:12:15.3|Trace|EventAggregator|Publishing CommandExecutedEvent
  2025-10-03 22:12:15.3|Trace|EventAggregator|CommandExecutedEvent -> TaskManager
  2025-10-03 22:12:15.3|Trace|EventAggregator|DownloadsProcessedEvent <~ NotificationService
  2025-10-03 22:12:15.3|Trace|EventAggregator|CommandExecutedEvent <- TaskManager
  2025-10-03 22:12:15.3|Trace|EventAggregator|CommandExecutedEvent -> TaskController
  2025-10-03 22:12:15.3|Trace|EventAggregator|CommandExecutedEvent <- TaskController
  2025-10-03 22:12:15.3|Trace|EventAggregator|CommandExecutedEvent -> QualityDefinitionController
  2025-10-03 22:12:15.3|Trace|EventAggregator|CommandExecutedEvent <- QualityDefinitionController
  2025-10-03 22:12:15.3|Trace|CommandExecutor|ProcessMonitoredDownloadsCommand <- DownloadProcessingService [00:00:00.2862019]
```

</details>

### Anything else?

<img width="678" height="182" alt="Image" src="https://github.com/user-attachments/assets/1bdde1ef-66d6-4149-8faa-ff415ecdede5" />

`2025` is not parsed as "Season" but as "S20 E25" so mapping fails.  
This is expected and the ticket is not for adjusting the parser. The ticket is for adjusting the `NotificationService` to correctly deal with unexpected inputs
````

# Where the work likely starts

The file finder's guess from the ticket, not checked; the cause may be elsewhere.

- `src/NzbDrone.Core/Notifications/NotificationService.cs`

# Where the value goes (D458)

From the data the starting points hold, forward: what reads it, what those readers call with it, up to 5 steps, stopping where it leaves the app. Every place after the start is 🟡 "may carry the value": the graph records calls, not which argument carries what. A change to how the value is handled may be needed at any of them, not only at the first.

| place | where | how it gets there | leaves the app here |
|---|---|---|---|
| ✅ V1 `ManualInteractionRequiredEvent.Episode` | `src/NzbDrone.Core/Download/ManualInteractionRequiredEvent.cs:9` | the data the starting point holds |  |
| ✅ V2 `ManualInteractionRequiredMessage.Episode` | `src/NzbDrone.Core/Notifications/ManualInteractionRequiredMessage.cs:13` | the data the starting point holds |  |
| ✅ V3 `ManualInteractionRequiredMessage.Quality` | `src/NzbDrone.Core/Notifications/ManualInteractionRequiredMessage.cs:15` | the data the starting point holds |  |
| ✅ V4 `ParsedEpisodeInfo.Quality` | `src/NzbDrone.Core/Parser/Model/ParsedEpisodeInfo.cs:15` | the data the starting point holds |  |
| ✅ V5 `RemoteEpisode.Episodes` | `src/NzbDrone.Core/Parser/Model/RemoteEpisode.cs:19` | the data the starting point holds |  |
| ✅ V6 `RemoteEpisode.ParsedEpisodeInfo` | `src/NzbDrone.Core/Parser/Model/RemoteEpisode.cs:15` | the data the starting point holds |  |
| 🟡 V7 `ManualInteractionRequiredEvent.ctor` | `src/NzbDrone.Core/Download/ManualInteractionRequiredEvent.cs:13` | reads `ManualInteractionRequiredEvent.Episode` (from V1) |  |
| 🟡 V8 `NotificationService.Handle` | `src/NzbDrone.Core/Notifications/NotificationService.cs:340` | reads `ManualInteractionRequiredEvent.Episode` (from V1) |  |
| 🟡 V9 `Discord.OnManualInteractionRequired` | `src/NzbDrone.Core/Notifications/Discord/Discord.cs:536` | reads `ManualInteractionRequiredMessage.Episode` (from V2) |  |
| 🟡 V10 `WebhookBase.BuildManualInteractionRequiredPayload` | `src/NzbDrone.Core/Notifications/Webhook/WebhookBase.cs:197` | reads `ManualInteractionRequiredMessage.Episode` (from V2) |  |
| 🟡 V11 `ReleaseController.DownloadRelease` | `src/Sonarr.Api.V3/Indexers/ReleaseController.cs:69` | reads `ParsedEpisodeInfo.Quality` (from V4) |  |
| 🟡 V12 `ReleaseResourceMapper.ToResource` | `src/Sonarr.Api.V3/Indexers/ReleaseResource.cs:99` | reads `ParsedEpisodeInfo.Quality` (from V4) |  |
| 🟡 V13 `BlocklistService.Block` | `src/NzbDrone.Core/Blocklisting/BlocklistService.cs:74` | reads `ParsedEpisodeInfo.Quality` (from V4) | saves to the table `Blocklist` |
| 🟡 V14 `CustomFormatCalculationService.ParseCustomFormat` | `src/NzbDrone.Core/CustomFormats/CustomFormatCalculationService.cs:61` | reads `ParsedEpisodeInfo.Quality` (from V4) |  |
| 🟡 V15 `CustomFormatCalculationService.ParseCustomFormat` | `src/NzbDrone.Core/CustomFormats/CustomFormatCalculationService.cs:87` | reads `ParsedEpisodeInfo.Quality` (from V4) |  |
| 🟡 V16 `HistoryService.Handle` | `src/NzbDrone.Core/History/HistoryService.cs:138` | reads `ParsedEpisodeInfo.Quality` (from V4) | saves to the table `History` |
| 🟡 V17 `PendingReleaseService.AddMany` | `src/NzbDrone.Core/Download/Pending/PendingReleaseService.cs:92` | reads `RemoteEpisode.Episodes` (from V5) | saves to the table `PendingReleases` |
| 🟡 V18 `Pneumatic.Download` | `src/NzbDrone.Core/Download/Clients/Pneumatic/Pneumatic.cs:38` | reads `RemoteEpisode.ParsedEpisodeInfo` (from V6) | ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Download/Clients/Pneumatic/Pneumatic.cs:54`) |
| 🟡 V19 `PendingReleaseService.Insert` | `src/NzbDrone.Core/Download/Pending/PendingReleaseService.cs:519` | reads `RemoteEpisode.ParsedEpisodeInfo` (from V6) | saves to the table `PendingReleases` |
| 🟡 V20 `HistoryService.Handle` | `src/NzbDrone.Core/History/HistoryService.cs:233` | reads `RemoteEpisode.ParsedEpisodeInfo` (from V6) | saves to the table `History` |
| 🟡 V21 `HistoryService.Handle` | `src/NzbDrone.Core/History/HistoryService.cs:330` | reads `RemoteEpisode.ParsedEpisodeInfo` (from V6) | saves to the table `History` |
| 🟡 V22 `DiscordProxy.SendPayload` | `src/NzbDrone.Core/Notifications/Discord/DiscordProxy.cs:25` | `Discord.OnManualInteractionRequired` calls it with the value (through `IDiscordProxy.SendPayload`) (from V9) | ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Notifications/Discord/DiscordProxy.cs:37`) |
| 🟡 V23 `EpisodeService.GetEpisode` | `src/NzbDrone.Core/Tv/EpisodeService.cs:63` | `ReleaseController.DownloadRelease` calls it with the value (through `IEpisodeService.GetEpisode`) (from V11) | reads the table `Episodes` (the value may be in the query) |
| 🟡 V24 `EpisodeService.GetEpisodes` | `src/NzbDrone.Core/Tv/EpisodeService.cs:68` | `ReleaseController.DownloadRelease` calls it with the value (through `IEpisodeService.GetEpisodes`) (from V11) | reads the table `Episodes` (the value may be in the query) |
| 🟡 V25 `SeriesService.GetSeries` | `src/NzbDrone.Core/Tv/SeriesService.cs:62` | `ReleaseController.DownloadRelease` calls it with the value (through `ISeriesService.GetSeries`) (from V11) | reads the table `Series` (the value may be in the query) |

- 779 more place(s) within 5 steps past the cap of 15 (where the value leaves the app is always listed): `stangent graph value <id>` lists them all.
- 48 place(s) one step past the last one walked, not listed.
- 9 call(s) to a member with more than 3 implementations: listed, not followed.
- 42 call(s) into code the graph doesn't hold (a library), not followed.
- 54 call(s) to a method taking no argument, left out: the value can't go in as one.

# The failing test

`NzbDrone.Core.Test.NotificationTests.NotificationServiceFixture.should_send_manual_interaction_notification_when_episodes_cannot_be_determined` in `src/NzbDrone.Core.Test/NotificationTests/NotificationServiceFixture.cs`, committed on this branch before you started. **Don't edit it.**

```csharp
using System.Collections.Generic;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.NotificationTests
{
    [TestFixture]
    public class NotificationServiceFixture : CoreTest<NotificationService>
    {
        [Test]
        public void should_send_manual_interaction_notification_when_episodes_cannot_be_determined()
        {
            var remoteEpisode = new RemoteEpisode
            {
                Series = new Series { Title = "Formula1", SeriesType = SeriesTypes.Standard },
                Episodes = new List<Episode>(),
                ParsedEpisodeInfo = new ParsedEpisodeInfo { Quality = new QualityModel(Quality.WEBDL1080p) }
            };

            var trackedDownload = new TrackedDownload
            {
                RemoteEpisode = remoteEpisode,
                DownloadItem = new DownloadClientItem { Title = "Formula1.2025.Round18.Singapore.FP1" }
            };

            var notification = new Mock<INotification>();
            notification.SetupGet(n => n.Definition).Returns(new NotificationDefinition { Id = 1, Name = "Test" });

            Mocker.GetMock<INotificationFactory>()
                .Setup(f => f.OnManualInteractionEnabled(It.IsAny<bool>()))
                .Returns(new List<INotification> { notification.Object });

            // The event aggregator swallows handler exceptions and only logs them, so do the same here.
            try
            {
                Subject.Handle(new ManualInteractionRequiredEvent(trackedDownload, null));
            }
            catch (System.InvalidOperationException)
            {
            }

            notification.Verify(n => n.OnManualInteractionRequired(It.IsAny<ManualInteractionRequiredMessage>()), Times.Once());
        }
    }
}
```

How it failed on the unchanged code:

````text
Moq.MockException : 
Expected invocation on the mock once, but was 0 times: n => n.OnManualInteractionRequired(It.IsAny<ManualInteractionRequiredMessage>())

Performed invocations:

   Mock<INotification:1> (n):
   No invocations performed.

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
