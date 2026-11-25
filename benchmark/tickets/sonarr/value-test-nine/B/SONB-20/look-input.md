# Instructions

Your fix passes every check: the failing test passes and nothing else broke. Before it's handed in, take **a second
look** (D461). You now know exactly what the flaw was. The same flaw often sits in a second place too: a sibling
validator with the same wrong rule, a second message builder that reads the same empty list, the code that builds a URL
from the host the validator now accepts. The code graph lists the places the ticket's value may reach that your change
didn't touch. Go through **each one**:

1. Open the place in the code (its file and lines are given) and read it.
2. If it has **the same flaw** you fixed, fix it the same way now, in your current folder, and answer `fixed` with one
   line saying what you changed.
3. If it doesn't, answer `not-same` with one line saying why, and copy into `line` **one line of that place's code,
   word for word**, that shows it (the line that already handles the case, or that never sees the value). Code checks
   the line is inside that place's lines.

Answer every place once; code refuses a place left out, a `fixed` place whose lines are unchanged, and a quoted line that
isn't in that place. List every file you edit now in `changes`, with the same fields as your fix's plan: its `why` is
either `test` with the full name of a test listed below, or `ticket` with words copied **word for word** from the ticket
below (at least 4 words, or a whole line). The ticket's key alone (`SONB-15`) is not a quote, and code refuses it.
Then build and run the tests with the commands given: code runs every check again on your new edits; if one fails you
get one retry with the failure, and if it fails again your edits are put back and your first fix stands. Don't change
anything else, and never edit the failing test.

# Output schema

```json
{
  "$schema": "http://json-schema.org/draft-07/schema#",
  "$id": "urn:stangent:schema:second-look-output:v1",
  "title": "What the fixer returns on its second look (Phase 4, D461)",
  "description": "After every code check passed, the fixer is shown its own change and every place on the ticket's value path its change didn't touch (D458). For each place it answers `fixed` (it changed that place now, with the same fix) or `not-same` (the place doesn't have the flaw it fixed: why, and a line it quotes from that place's code). Code checks every place answered once, a `fixed` place's lines now changed, a `not-same` line found word for word inside that place's lines at the base; any file the look edits is listed in `changes`, and every code check runs again. Edits that fail a check are put back; the green fix stands.",
  "type": "object",
  "required": ["places"],
  "additionalProperties": false,
  "properties": {
    "places": {
      "type": "array", "maxItems": 40,
      "items": {
        "type": "object", "required": ["place", "answer", "why"], "additionalProperties": false,
        "properties": {
          "place": { "description": "The place's id, as your input lists it (V1, V2, …).", "type": "string", "pattern": "^V[0-9]+$" },
          "answer": { "description": "fixed: you changed this place now, because it had the same flaw; not-same: it doesn't have the flaw.", "enum": ["fixed", "not-same"] },
          "why": { "description": "One line: what you changed there, or why it doesn't have the flaw.", "type": "string", "minLength": 10, "maxLength": 400 },
          "line": { "description": "not-same, for a place with a file: one line of that place's code, copied word for word, that shows it doesn't have the flaw.", "type": "string", "minLength": 3, "maxLength": 400 }
        }
      }
    },
    "changes": {
      "description": "Every file you edited on this look, as in your fix's plan (the same fields); empty when you changed nothing.",
      "type": "array", "maxItems": 20,
      "items": {
        "type": "object", "required": ["file", "why"], "additionalProperties": false,
        "properties": {
          "file": { "description": "The file changed, relative to the repo root (the worktree), forward slashes.", "type": "string", "minLength": 1 },
          "point": { "description": "The method, property or type changed, as the code graph names it at the base commit: a graph id, or a name like OrderService.Place declared in that file.", "type": "string", "minLength": 1 },
          "why": {
            "description": "Exactly one cited reason (D344): the ticket's words quoted, an FSD section from the bundle with a quote from it, or a failing test's full name.",
            "type": "object", "required": ["kind"], "additionalProperties": false,
            "properties": {
              "kind": { "enum": ["ticket", "fsd", "test"] },
              "quote": { "type": "string", "minLength": 3, "maxLength": 600 },
              "section": { "type": "string", "minLength": 1 },
              "test": { "type": "string", "minLength": 1 }
            }
          }
        }
      }
    },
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

# The failing test your fix turns green

- `NzbDrone.Core.Test.Extras.Metadata.Consumers.Plex.SeriesMetadataFixture.should_use_special_episode_number_in_plexmatch_for_specials` in `src/NzbDrone.Core.Test/Extras/Metadata/Consumers/Plex/SeriesMetadataFixture.cs`

# Your change (SONB-20)

Passing every check, uncommitted in your current folder:

```diff
diff --git a/src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs b/src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs
index 62adc4be09..6c999d3b72 100644
--- a/src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs
+++ b/src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs
@@ -73,7 +73,7 @@ public override MetadataFileResult SeriesMetadata(Series series, SeriesMetadataR
 
                     if (episodeFile.SeasonNumber == 0)
                     {
-                        episodeFormat = $"SP{episodesInFile.First():00}";
+                        episodeFormat = $"SP{string.Join("-", episodesInFile.Select(e => $"{e.EpisodeNumber:00}"))}";
                     }
 
                     content.AppendLine($"Episode: {episodeFormat}: {episodeFile.RelativePath}");

```

# The places to look at

Where the ticket's value may go (🟡: the graph records calls, not which argument carries what) and your change didn't touch. Answer each.

| place | where | how the value gets there | leaves the app here |
|---|---|---|---|
| V1 `PlexMetadata._episodeService` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs` lines 14–14 | the data the starting point holds |  |
| V2 `PlexMetadata._mediaFileService` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs` lines 15–15 | the data the starting point holds |  |
| V3 `ModelBase.Id` | `src/NzbDrone.Core/Datastore/ModelBase.cs` lines 8–8 | the data the starting point holds | is stored in the column `AutoTagging.Id`; is stored in the column `Blocklist.Id`; is stored in the column `Commands.Id`; is stored in the column `Config.Id`; is stored in the column `CustomFilters.Id`; is stored in the column `CustomFormats.Id`; is stored in the column `DelayProfiles.Id`; is stored in the column `DownloadClientStatus.Id`; is stored in the column `DownloadClients.Id`; is stored in the column `DownloadHistory.Id`; is stored in the column `EpisodeFiles.Id`; is stored in the column `Episodes.Id`; is stored in the column `ExtraFiles.Id`; is stored in the column `History.Id`; is stored in the column `ImportListExclusions.Id`; is stored in the column `ImportListItems.Id`; is stored in the column `ImportListStatus.Id`; is stored in the column `ImportLists.Id`; is stored in the column `IndexerStatus.Id`; is stored in the column `Indexers.Id`; is stored in the column `Logs.Id`; is stored in the column `Metadata.Id`; is stored in the column `MetadataFiles.Id`; is stored in the column `NamingConfig.Id`; is stored in the column `NotificationStatus.Id`; is stored in the column `Notifications.Id`; is stored in the column `PendingReleases.Id`; is stored in the column `QualityDefinitions.Id`; is stored in the column `QualityProfiles.Id`; is stored in the column `ReleaseProfiles.Id`; is stored in the column `RemotePathMappings.Id`; is stored in the column `RootFolders.Id`; is stored in the column `SceneMappings.Id`; is stored in the column `ScheduledTasks.Id`; is stored in the column `Series.Id`; is stored in the column `SubtitleFiles.Id`; is stored in the column `Tags.Id`; is stored in the column `UpdateHistory.Id`; is stored in the column `Users.Id` |
| V4 `PlexMetadataSettings.EpisodeMappings` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadataSettings.cs` lines 24–25 | the data the starting point holds |  |
| V5 `PlexMetadataSettings.SeriesPlexMatchFile` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadataSettings.cs` lines 21–22 | the data the starting point holds |  |
| V6 `MetadataBase.Settings` | `src/NzbDrone.Core/Extras/Metadata/MetadataBase.cs` lines 52–52 | the data the starting point holds |  |
| V7 `EpisodeFile.RelativePath` | `src/NzbDrone.Core/MediaFiles/EpisodeFile.cs` lines 17–17 | the data the starting point holds | is stored in the column `EpisodeFiles.RelativePath` |
| V8 `EpisodeFile.SeasonNumber` | `src/NzbDrone.Core/MediaFiles/EpisodeFile.cs` lines 16–16 | the data the starting point holds | is stored in the column `EpisodeFiles.SeasonNumber` |
| V9 `Episode.EpisodeFileId` | `src/NzbDrone.Core/Tv/Episode.cs` lines 20–20 | the data the starting point holds | is stored in the column `Episodes.EpisodeFileId` |
| V10 `Episode.EpisodeNumber` | `src/NzbDrone.Core/Tv/Episode.cs` lines 22–22 | the data the starting point holds | is stored in the column `Episodes.EpisodeNumber` |
| V11 `Series.ImdbId` | `src/NzbDrone.Core/Tv/Series.cs` lines 27–27 | the data the starting point holds | is stored in the column `Series.ImdbId` |
| V12 `Series.Title` | `src/NzbDrone.Core/Tv/Series.cs` lines 31–31 | the data the starting point holds | is stored in the column `Series.Title` |
| V13 `Series.TvdbId` | `src/NzbDrone.Core/Tv/Series.cs` lines 24–24 | the data the starting point holds | is stored in the column `Series.TvdbId` |
| V14 `Series.Year` | `src/NzbDrone.Core/Tv/Series.cs` lines 49–49 | the data the starting point holds | is stored in the column `Series.Year` |
| V15 `PlexMetadata.ctor` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs` lines 17–21 | reads `PlexMetadata._episodeService` |  |
| V16 `CommandController.StartCommand` | `src/Sonarr.Api.V3/Commands/CommandController.cs` lines 51–79 | reads `ModelBase.Id` | ❓ queues work through IManageCommandQueue.Push whose type is known only at runtime: command (`src/Sonarr.Api.V3/Commands/CommandController.cs:75`) |
| V17 `CommandController.StartCommand` | `src/Sonarr.Api.V5/Commands/CommandController.cs` lines 47–80 | reads `ModelBase.Id` | ❓ queues work through IManageCommandQueue.Push whose type is known only at runtime: command (`src/Sonarr.Api.V5/Commands/CommandController.cs:76`) |
| V18 `AutoTaggingService.AllDictionary` | `src/NzbDrone.Core/AutoTagging/AutoTaggingService.cs` lines 41–44 | reads `ModelBase.Id` | reads the table `AutoTagging` (the value may be in the query) |
| V19 `BlocklistService.Block` | `src/NzbDrone.Core/Blocklisting/BlocklistService.cs` lines 75–99 | reads `ModelBase.Id` | saves to the table `Blocklist` |
| V20 `CustomFormatService.AllDictionary` | `src/NzbDrone.Core/CustomFormats/CustomFormatService.cs` lines 35–38 | reads `ModelBase.Id` | reads the table `CustomFormats` (the value may be in the query) |
| V21 `BasicRepository.ctor` | `src/NzbDrone.Core/Datastore/BasicRepository.cs` lines 76–92 | reads `ModelBase.Id` | ❓ reflection: Type.GetProperty (`src/NzbDrone.Core/Datastore/BasicRepository.cs:84`) |
| V22 `DownloadHistoryService.Handle` | `src/NzbDrone.Core/Download/History/DownloadHistoryService.cs` lines 95–122 | reads `ModelBase.Id` | saves to the table `DownloadHistory` |
| V23 `PendingReleaseRepository.WithoutFallback` | `src/NzbDrone.Core/Download/Pending/PendingReleaseRepository.cs` lines 32–39 | reads `ModelBase.Id` | reads the table `PendingReleases` (the value may be in the query) |
| V24 `PendingReleaseService.AddMany` | `src/NzbDrone.Core/Download/Pending/PendingReleaseService.cs` lines 102–170 | reads `ModelBase.Id` | saves to the table `PendingReleases` |
| V25 `PendingReleaseService.Insert` | `src/NzbDrone.Core/Download/Pending/PendingReleaseService.cs` lines 530–548 | reads `ModelBase.Id` | saves to the table `PendingReleases` |

# Where you work

Your current folder is the worktree, with your fix in it.

| what | command |
|---|---|
| build | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` |
| run tests | `dotnet test 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' …` |
| run tests | `dotnet test --project 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' …` |

# Your limits

- At most 15 turns and $0.5 for this look.
- Edit only files in your current folder; never the failing test, `.stangent/`, `.git/` or `stangent.yaml`. Don't commit.
