# Answers to grade

## GATE-1

### Report

# Episodes with a poor-quality file don't show up in Missing

### What happens
I have several episodes that I only have in SD, and my quality profile wants 1080p. None of them appear on the Wanted > Missing page, so I have no way to see them alongside the episodes I still need.

### What I expected
I expected Missing to also list episodes whose file isn't good enough yet, so I can search for better copies from the same place.

### Steps
1. Have a series with a quality profile whose cutoff is 1080p.
2. Import an SD file for one of its aired, monitored episodes.
3. Open Wanted > Missing.
4. The episode isn't in the list.

### Key

```json
{
 "key": "GATE-1",
 "verdict": "works-as-specified",
 "section": "Wanted \u203a Missing episodes",
 "sectionAlso": [],
 "fsdSays": "Episodes whose file exists but whose quality is below the cutoff are not listed here.",
 "codeDoes": "The Missing endpoint only returns episodes with no file (EpisodeFileId == 0); episodes with a below-cutoff file are served by the separate cutoff-unmet query.",
 "places": [
  {
   "file": "src/NzbDrone.Core/Tv/EpisodeRepository.cs",
   "line": 294,
   "note": "Missing query filters on EpisodeFileId == 0"
  },
  {
   "file": "src/Sonarr.Api.V5/Wanted/MissingController.cs",
   "line": 77,
   "note": "Missing page uses EpisodesWithoutFiles"
  },
  {
   "file": "src/NzbDrone.Core/Tv/EpisodeRepository.cs",
   "line": 323,
   "note": "below-cutoff episodes (EpisodeFileId != 0) live in a separate cutoff-unmet query"
  }
 ],
 "placeRule": "Code showing the Missing list is built only from episodes without a file, excluding episodes that have a file below cutoff.",
 "evidence": [
  {
   "tool": "Grep",
   "pattern": "EpisodesWithoutFiles",
   "found": "src/Sonarr.Api.V5/Wanted/MissingController.cs:77: var resource = pagingSpec.ApplyToPage(spec => _episodeService.EpisodesWithoutFiles(spec, includeSpecials, seriesTags), ...)"
  },
  {
   "tool": "Read",
   "path": "src/NzbDrone.Core/Tv/EpisodeRepository.cs",
   "found": "294: .Where<Episode>(f => f.EpisodeFileId == 0)"
  },
  {
   "tool": "Read",
   "path": "src/NzbDrone.Core/Tv/EpisodeRepository.cs",
   "found": "323: .Where<Episode>(e => e.EpisodeFileId != 0) (EpisodesWhereCutoffUnmetBuilder)"
  }
 ]
}
```

### Answer X

```json
{
 "verdict": "works-as-specified",
 "section": "Wanted \u203a Missing episodes",
 "fsdSays": "The missing screen lists only monitored aired episodes with no file on disk, and explicitly does not list episodes whose file exists but is below the cutoff.",
 "codeDoes": "The Missing endpoint lists only episodes with EpisodeFileId == 0 that have aired, so an episode with an SD file is excluded even when it is below the cutoff.",
 "places": [
  "src/NzbDrone.Core/Tv/EpisodeRepository.cs:294",
  "src/NzbDrone.Core/Tv/EpisodeRepository.cs:290",
  "src/Sonarr.Api.V3/Wanted/MissingController.cs:51",
  "src/Sonarr.Api.V3/Wanted/MissingController.cs:44"
 ]
}
```

### Answer Y

```json
{
 "verdict": "works-as-specified",
 "section": "Wanted \u203a Missing episodes",
 "fsdSays": "The missing screen lists only monitored aired episodes with no file on disk, and explicitly excludes episodes whose file exists but is below the cutoff.",
 "codeDoes": "The Missing endpoint queries episodes with EpisodeFileId == 0 that have aired, so an episode with an SD file imported is never listed, regardless of the cutoff.",
 "places": [
  "src/NzbDrone.Core/Tv/EpisodeRepository.cs:294",
  "src/NzbDrone.Core/Tv/EpisodeRepository.cs:290",
  "src/Sonarr.Api.V5/Wanted/MissingController.cs:77",
  "src/Sonarr.Api.V5/Wanted/MissingController.cs:50"
 ]
}
```

## GATE-2

### Report

# Calendar feed events for daily shows have no date or episode number in the title

### What happens
In my phone's calendar (subscribed to the iCal link), events for my daily talk shows only say the show name and the episode title, e.g. "Late Show - Guest Name". Regular shows get "Show - 3x05 - Title".

### What I expected
I expected daily shows to also carry something identifying in the event title (the air date or an episode number), like the other shows do.

### Steps
1. Add a series and set its series type to Daily.
2. Open Calendar > iCal link and subscribe to the feed in a calendar app.
3. Look at an upcoming event for the daily show: the title is only "Series - Episode Title".

### Key

```json
{
 "key": "GATE-2",
 "verdict": "fsd-silent",
 "section": null,
 "sectionAlso": [],
 "fsdSays": "",
 "codeDoes": "For series of type Daily the iCal event summary is \"{series title} - {episode title}\", while other types get \"{series title} - {season}x{episode} - {episode title}\".",
 "places": [
  {
   "file": "src/Sonarr.Api.V5/Calendar/CalendarFeedController.cs",
   "line": 90,
   "note": "Daily summary: series title - episode title"
  },
  {
   "file": "src/Sonarr.Api.V5/Calendar/CalendarFeedController.cs",
   "line": 93,
   "note": "Other types include SxEE"
  },
  {
   "file": "src/Sonarr.Api.V3/Calendar/CalendarFeedController.cs",
   "line": 91,
   "note": "Same logic in v3 feed"
  }
 ],
 "placeRule": "The iCal feed code that builds the event summary and omits season/episode number or date for daily series.",
 "evidence": [
  {
   "tool": "Read",
   "path": "src/Sonarr.Api.V5/Calendar/CalendarFeedController.cs",
   "found": "89-90: case SeriesTypes.Daily: occurrence.Summary = $\"{series.Title} - {episode.Title}\";"
  },
  {
   "tool": "Read",
   "path": "src/Sonarr.Api.V5/Calendar/CalendarFeedController.cs",
   "found": "93: occurrence.Summary = $\"{series.Title} - {episode.SeasonNumber}x{episode.EpisodeNumber:00} - {episode.Title}\";"
  },
  {
   "tool": "Read",
   "path": "_gate/fsd.md",
   "found": "59-61: iCal feed covers window, can be limited to tags and premieres only; nothing about event titles"
  }
 ]
}
```

### Answer X

```json
{
 "verdict": "fsd-silent",
 "section": null,
 "fsdSays": "",
 "codeDoes": "The iCal feed builds the event title as \"Series - Episode Title\" for Daily series, and as \"Series - SxEE - Episode Title\" for other series types.",
 "places": [
  "src/Sonarr.Api.V5/Calendar/CalendarFeedController.cs:89",
  "src/Sonarr.Api.V5/Calendar/CalendarFeedController.cs:90",
  "src/Sonarr.Api.V3/Calendar/CalendarFeedController.cs:90",
  "src/Sonarr.Api.V3/Calendar/CalendarFeedController.cs:91",
  "src/Sonarr.Api.V3/Calendar/CalendarFeedController.cs:94"
 ]
}
```

### Answer Y

```json
{
 "verdict": "fsd-silent",
 "section": null,
 "fsdSays": "",
 "codeDoes": "The iCal feed builds the event title for Daily series as \"Series - Episode Title\" with no date or episode number, while other series types get \"Series - SxEE - Title\".",
 "places": [
  "src/Sonarr.Api.V5/Calendar/CalendarFeedController.cs:87",
  "src/Sonarr.Api.V3/Calendar/CalendarFeedController.cs:88"
 ]
}
```

## GATE-3

### Report

# Deleting a series leaves its folder and files on disk

### What happens
I deleted a series from the library and clicked Delete without changing anything in the dialog. The series disappeared from Sonarr, but its folder and all the video files are still on my drive.

### What I expected
I expected deleting a series to remove its folder and files too, so I don't have to go and clean up the disk by hand.

### Steps
1. Open a series that has downloaded episodes.
2. Click Delete.
3. Leave the dialog as it opens and press Delete.
4. Check the series' folder on disk: it is still there with all files.

### Key

```json
{
 "key": "GATE-3",
 "verdict": "bug",
 "section": "1 Library \u203a 1.2 Series details",
 "sectionAlso": [],
 "fsdSays": "Deleting a series always deletes its folder and all its files from disk.",
 "codeDoes": "The delete dialog has a 'Delete Series Folder / Delete Episode Files' checkbox that starts unticked, and the backend only removes files when deleteFiles is true (default false).",
 "places": [
  {
   "file": "frontend/src/Series/Delete/DeleteSeriesModalContent.tsx",
   "line": 42,
   "note": "deleteFiles state defaults to false"
  },
  {
   "file": "src/Sonarr.Api.V5/Series/SeriesController.cs",
   "line": 244,
   "note": "DeleteSeries(int id, bool deleteFiles = false, ...)"
  },
  {
   "file": "src/NzbDrone.Core/MediaFiles/MediaFileDeletionService.cs",
   "line": 179,
   "note": "files only deleted if message.DeleteFiles"
  }
 ],
 "placeRule": "Code showing that deleting a series removes the folder/files only when an optional delete-files flag is set.",
 "evidence": [
  {
   "tool": "Read",
   "path": "frontend/src/Series/Delete/DeleteSeriesModalContent.tsx",
   "found": "42: const [deleteFiles, setDeleteFiles] = useState(false);"
  },
  {
   "tool": "Grep",
   "pattern": "bool deleteFiles",
   "found": "src/Sonarr.Api.V5/Series/SeriesController.cs:244: public NoContent DeleteSeries(int id, bool deleteFiles = false, bool addImportListExclusion = false)"
  },
  {
   "tool": "Grep",
   "pattern": "message.DeleteFiles",
   "found": "src/NzbDrone.Core/MediaFiles/MediaFileDeletionService.cs:179: if (message.DeleteFiles)"
  }
 ]
}
```

### Answer X

```json
{
 "verdict": "bug",
 "section": "1 Library \u203a 1.2 Series details",
 "fsdSays": "Deleting a series always deletes its folder and all its files from disk.",
 "codeDoes": "The delete dialog starts with the \"delete files\" checkbox unticked, and the API defaults deleteFiles to false, so the files are removed only when the user ticks the box; otherwise only the series record is removed and the folder and files stay on disk.",
 "places": [
  "frontend/src/Series/Delete/DeleteSeriesModalContent.tsx:42",
  "src/Sonarr.Api.V5/Series/SeriesController.cs:244",
  "src/Sonarr.Api.V3/Series/SeriesController.cs:211",
  "src/NzbDrone.Core/MediaFiles/MediaFileDeletionService.cs:179",
  "frontend/src/Series/Index/Select/Delete/DeleteSeriesModalContent.tsx:32"
 ]
}
```

### Answer Y

```json
{
 "verdict": "bug",
 "section": "1 Library \u203a 1.2 Series details",
 "fsdSays": "Deleting a series always deletes its folder and all its files from disk.",
 "codeDoes": "The delete dialog starts with \"Delete Files\" unticked (false) and the API defaults deleteFiles to false, so the folder and files are removed only if the user ticks the option.",
 "places": [
  "frontend/src/Series/Delete/DeleteSeriesModalContent.tsx:42",
  "src/NzbDrone.Core/MediaFiles/MediaFileDeletionService.cs:179",
  "src/Sonarr.Api.V3/Series/SeriesController.cs:211",
  "src/Sonarr.Api.V5/Series/SeriesController.cs:244",
  "frontend/src/Series/Index/Select/Delete/DeleteSeriesModalContent.tsx:32"
 ]
}
```

## GATE-4

### Report

# Delay profile accepts absurdly large delays

### What happens
I mistyped the Usenet delay as 5256000 minutes (meant 525) and the delay profile saved without complaint. Nothing got grabbed for that series for days until I noticed.

### What I expected
I expected some sensible upper limit or at least a warning when the delay is huge (years long).

### Steps
1. Go to Settings > Profiles and edit or add a delay profile.
2. Enter 5256000 in Usenet Delay (or Torrent Delay).
3. Save: it is accepted with no error or warning.

### Key

```json
{
 "key": "GATE-4",
 "verdict": "fsd-silent",
 "section": null,
 "sectionAlso": [],
 "fsdSays": "",
 "codeDoes": "Usenet and Torrent delay are only validated to be >= 0; there is no upper limit in the validator or the number inputs.",
 "places": [
  {
   "file": "src/Sonarr.Api.V5/Profiles/Delay/DelayProfileController.cs",
   "line": 25,
   "note": "UsenetDelay GreaterThanOrEqualTo(0) only"
  },
  {
   "file": "src/Sonarr.Api.V5/Profiles/Delay/DelayProfileController.cs",
   "line": 26,
   "note": "TorrentDelay GreaterThanOrEqualTo(0) only"
  },
  {
   "file": "frontend/src/Settings/Profiles/Delay/EditDelayProfileModalContent.tsx",
   "line": 176,
   "note": "number input with no max"
  }
 ],
 "placeRule": "The delay profile validation or input showing only a lower bound (no maximum) on the delay values.",
 "evidence": [
  {
   "tool": "Grep",
   "pattern": "RuleFor|Delay (DelayProfileController.cs)",
   "found": "src/Sonarr.Api.V5/Profiles/Delay/DelayProfileController.cs:25: SharedValidator.RuleFor(d => d.UsenetDelay).GreaterThanOrEqualTo(0);"
  },
  {
   "tool": "Grep",
   "pattern": "RuleFor|Delay (DelayProfileController.cs)",
   "found": "src/Sonarr.Api.V5/Profiles/Delay/DelayProfileController.cs:26: SharedValidator.RuleFor(d => d.TorrentDelay).GreaterThanOrEqualTo(0);"
  },
  {
   "tool": "Grep",
   "pattern": "Delay (EditDelayProfileModalContent.tsx)",
   "found": "frontend/src/Settings/Profiles/Delay/EditDelayProfileModalContent.tsx:176-180: <FormInput type={inputTypes.NUMBER} name=\"usenetDelay\" unit=\"minutes\" ...> (no max)"
  },
  {
   "tool": "Read",
   "path": "_gate/fsd.md",
   "found": "132: Usenet Delay and Torrent Delay: in minutes; neither can be negative. (no upper limit stated)"
  }
 ]
}
```

### Answer X

```json
{
 "verdict": "fsd-silent",
 "section": null,
 "fsdSays": "",
 "codeDoes": "The API validators only require Usenet Delay and Torrent Delay to be at least 0, with no upper limit or warning, so 5256000 is saved.",
 "places": [
  "src/Sonarr.Api.V3/Profiles/Delay/DelayProfileController.cs:24",
  "src/Sonarr.Api.V5/Profiles/Delay/DelayProfileController.cs:25",
  "src/Sonarr.Api.V3/Profiles/Delay/DelayProfileResource.cs:14",
  "src/Sonarr.Api.V5/Profiles/Delay/DelayProfileResource.cs:12"
 ]
}
```

### Answer Y

```json
{
 "verdict": "fsd-silent",
 "section": "Settings \u203a Profiles \u203a Delay profiles",
 "fsdSays": "Usenet Delay and Torrent Delay are in minutes and cannot be negative, with no upper limit or warning mentioned.",
 "codeDoes": "The code only validates that the Usenet delay is at least 0, so a value like 5256000 is accepted with no maximum or warning.",
 "places": [
  "src/Sonarr.Api.V3/Profiles/Delay/DelayProfileController.cs:24",
  "src/Sonarr.Api.V5/Profiles/Delay/DelayProfileController.cs:25",
  "frontend/src/Settings/Profiles/Delay/EditDelayProfileModalContent.tsx:174"
 ]
}
```

## GATE-5

### Report

# Removing a download from the queue doesn't blocklist it

### What happens
I removed a bad release from the queue. The remove dialog has a blocklist dropdown that starts on "Do not Blocklist", and since I just clicked Remove, the release wasn't blocklisted. Sonarr grabbed the exact same release again later.

### What I expected
I expected that removing something from the queue would always blocklist that release so it never gets picked again.

### Steps
1. Open Activity > Queue with at least one item downloading.
2. Click the remove (X) button on an item.
3. Press Remove without touching the dropdowns.
4. Open Activity > Blocklist: the release isn't there.

### Key

```json
{
 "key": "GATE-5",
 "verdict": "bug",
 "section": "3 Activity \u203a 3.1 Queue",
 "sectionAlso": [],
 "fsdSays": "Removing an item from the queue always adds the release to the blocklist.",
 "codeDoes": "The remove dialog offers a blocklist choice (Do not Blocklist / Blocklist and Search / Blocklist Only) whose stored default is doNotBlocklist, and the API takes the blocklist method as a parameter.",
 "places": [
  {
   "file": "frontend/src/Activity/Queue/queueOptionsStore.ts",
   "line": 150,
   "note": "default blocklistMethod: 'doNotBlocklist'"
  },
  {
   "file": "frontend/src/Activity/Queue/RemoveQueueItemModal.tsx",
   "line": 109,
   "note": "'doNotBlocklist' option in the remove dialog"
  },
  {
   "file": "src/Sonarr.Api.V5/Queue/QueueController.cs",
   "line": 71,
   "note": "RemoveAction takes an optional blocklistMethod"
  }
 ],
 "placeRule": "Code showing queue removal can proceed without blocklisting (a do-not-blocklist option or default).",
 "evidence": [
  {
   "tool": "Grep",
   "pattern": "blocklist (frontend/src/Activity/Queue)",
   "found": "frontend/src/Activity/Queue/queueOptionsStore.ts:150: blocklistMethod: 'doNotBlocklist',"
  },
  {
   "tool": "Grep",
   "pattern": "blocklist (frontend/src/Activity/Queue)",
   "found": "frontend/src/Activity/Queue/RemoveQueueItemModal.tsx:109: key: 'doNotBlocklist',"
  },
  {
   "tool": "Grep",
   "pattern": "public .*Remove(Action|Many)?\\(",
   "found": "src/Sonarr.Api.V5/Queue/QueueController.cs:71: public Results<NoContent, NotFound> RemoveAction(int id, [FromQuery] QueueRemovalMethod? removalMethod, [FromQuery] QueueBlocklistMethod? blocklistMethod, ...)"
  }
 ]
}
```

### Answer X

```json
{
 "verdict": "bug",
 "section": "3 Activity \u203a 3.1 Queue",
 "fsdSays": "Removing an item from the queue always adds the release to the blocklist.",
 "codeDoes": "The remove dialog defaults to \"Do not Blocklist\" and the API's blocklist flag defaults to false, so a release is blocklisted only when the user explicitly picks a blocklist option; otherwise removal skips the blocklist.",
 "places": [
  "frontend/src/Activity/Queue/queueOptionsStore.ts:150",
  "src/Sonarr.Api.V3/Queue/QueueController.cs:358",
  "src/Sonarr.Api.V3/Queue/QueueController.cs:76",
  "frontend/src/Activity/Queue/RemoveQueueItemModal.tsx:106",
  "frontend/src/Activity/Queue/useQueue.ts:118"
 ]
}
```

### Answer Y

```json
{
 "verdict": "bug",
 "section": "3 Activity \u203a 3.1 Queue",
 "fsdSays": "Removing an item from the queue always adds the release to the blocklist.",
 "codeDoes": "The remove dialog defaults to \"Do not Blocklist\" and the API defaults blocklist to false, so a plain Remove only blocklists when the user picks a blocklist option.",
 "places": [
  "frontend/src/Activity/Queue/queueOptionsStore.ts:150",
  "frontend/src/Activity/Queue/RemoveQueueItemModal.tsx:106",
  "frontend/src/Activity/Queue/useQueue.ts:118",
  "src/Sonarr.Api.V3/Queue/QueueController.cs:76",
  "src/Sonarr.Api.V3/Queue/QueueController.cs:358"
 ]
}
```

## GATE-6

### Report

# Backups list should be in date order, oldest first

### What happens
System > Backups shows the most recent backup at the top and the oldest at the bottom. Clicking the column headers doesn't change the order.

### What I expected
I expected the list to run oldest to newest, like a timeline, so I can read through them in order.

### Steps
1. Have a few backups (manual and scheduled).
2. Open System > Backups.
3. The newest backup is at the top.

### Key

```json
{
 "key": "GATE-6",
 "verdict": "works-as-specified",
 "section": "System \u203a Backups",
 "sectionAlso": [],
 "fsdSays": "The backups screen lists the backups Sonarr has made, newest first, with their type, size and date.",
 "codeDoes": "The backup API orders backups by time descending and the backups table renders them in that order with no sortable columns.",
 "places": [
  {
   "file": "src/Sonarr.Api.V5/System/Backup/BackupController.cs",
   "line": 47,
   "note": ".OrderByDescending(b => b.Time)"
  },
  {
   "file": "frontend/src/System/Backup/Backups.tsx",
   "line": 118,
   "note": "table renders items as returned; columns not sortable"
  }
 ],
 "placeRule": "Code that orders the backup list newest first (descending by time).",
 "evidence": [
  {
   "tool": "Read",
   "path": "src/Sonarr.Api.V5/System/Backup/BackupController.cs",
   "found": "47: .OrderByDescending(b => b.Time)"
  },
  {
   "tool": "Read",
   "path": "frontend/src/System/Backup/Backups.tsx",
   "found": "21-47: columns type/name/size/time/actions without isSortable; 118: <Table columns={columns}>"
  }
 ]
}
```

### Answer X

```json
{
 "verdict": "works-as-specified",
 "section": "System \u203a Backups",
 "fsdSays": "The backups screen lists the backups newest first, with their type, size and date.",
 "codeDoes": "The backup API orders backups by time descending (newest first), and the frontend renders them in that order. The table columns have no sort handling, so clicking headers changes nothing.",
 "places": [
  "src/Sonarr.Api.V5/System/Backup/BackupController.cs:47",
  "src/Sonarr.Api.V3/System/Backup/BackupController.cs:48",
  "frontend/src/System/Backup/Backups.tsx:120",
  "frontend/src/System/Backup/Backups.tsx:21"
 ]
}
```

### Answer Y

```json
{
 "verdict": "works-as-specified",
 "section": "System \u203a Backups",
 "fsdSays": "The backups screen lists backups newest first, with their type, size and date.",
 "codeDoes": "The backup API endpoints sort backups by time descending, and the frontend renders them in that order with no sortable column headers.",
 "places": [
  "src/Sonarr.Api.V5/System/Backup/BackupController.cs:47",
  "src/Sonarr.Api.V3/System/Backup/BackupController.cs:48",
  "frontend/src/System/Backup/Backups.tsx:120"
 ]
}
```

## GATE-7

### Report

# iCal feed only covers one week back and four weeks ahead

### What happens
The calendar feed I subscribed to only contains episodes from the last 7 days and the next 28 days. Shows coming back in six weeks aren't in my calendar app yet.

### What I expected
I expected the feed to cover a bigger window: two weeks back and about two months ahead.

### Steps
1. Open Calendar and click the iCal link button.
2. Copy the link (with or without any of the options ticked) and subscribe in a calendar app.
3. Look for an episode airing 40 days from now: it isn't in the feed, while it shows in Sonarr's own calendar.

### Key

```json
{
 "key": "GATE-7",
 "verdict": "bug",
 "section": "2 Calendar",
 "sectionAlso": [],
 "fsdSays": "Sonarr can share the calendar as an iCal feed, which covers the previous 14 days and the next 60 days.",
 "codeDoes": "The feed defaults to pastDays = 7 and futureDays = 28, and the link built by the UI never passes other values.",
 "places": [
  {
   "file": "src/Sonarr.Api.V5/Calendar/CalendarFeedController.cs",
   "line": 30,
   "note": "pastDays = 7, futureDays = 28 defaults"
  },
  {
   "file": "src/Sonarr.Api.V3/Calendar/CalendarFeedController.cs",
   "line": 31,
   "note": "same defaults in v3 feed"
  },
  {
   "file": "frontend/src/Calendar/iCal/CalendarLinkModalContent.tsx",
   "line": 52,
   "note": "feed URL built without pastDays/futureDays"
  }
 ],
 "placeRule": "The iCal feed code setting its date window to 7 days back and 28 days ahead.",
 "evidence": [
  {
   "tool": "Grep",
   "pattern": "pastDays|futureDays",
   "found": "src/Sonarr.Api.V5/Calendar/CalendarFeedController.cs:30: public ... GetCalendarFeed(int pastDays = 7, int futureDays = 28, ...)"
  },
  {
   "tool": "Grep",
   "pattern": "pastDays|futureDays",
   "found": "src/Sonarr.Api.V3/Calendar/CalendarFeedController.cs:31: public IActionResult GetCalendarFeed(int pastDays = 7, int futureDays = 28, ...)"
  },
  {
   "tool": "Read",
   "path": "frontend/src/Calendar/iCal/CalendarLinkModalContent.tsx",
   "found": "52: let icalUrl = `${window.location.host}${window.Sonarr.urlBase}/feed/v5/calendar/Sonarr.ics?`; (only unmonitored, premieresOnly, asAllDay, tags appended)"
  }
 ]
}
```

### Answer X

```json
{
 "verdict": "bug",
 "section": "2 Calendar",
 "fsdSays": "The iCal feed covers the previous 14 days and the next 60 days.",
 "codeDoes": "The feed endpoint defaults to pastDays=7 and futureDays=28, and the UI link never passes those parameters, so the feed covers only 7 days back and 28 days ahead.",
 "places": [
  "src/Sonarr.Api.V5/Calendar/CalendarFeedController.cs:30",
  "src/Sonarr.Api.V5/Calendar/CalendarFeedController.cs:32",
  "src/Sonarr.Api.V3/Calendar/CalendarFeedController.cs:31",
  "src/Sonarr.Api.V3/Calendar/CalendarFeedController.cs:33"
 ]
}
```

### Answer Y

```json
{
 "verdict": "bug",
 "section": "2 Calendar",
 "fsdSays": "The iCal feed covers the previous 14 days and the next 60 days.",
 "codeDoes": "The feed endpoints default to pastDays = 7 and futureDays = 28, and the frontend's generated link never sets those parameters, so the feed covers only 7 days back and 28 days ahead.",
 "places": [
  "src/Sonarr.Api.V5/Calendar/CalendarFeedController.cs:30",
  "src/Sonarr.Api.V3/Calendar/CalendarFeedController.cs:31",
  "src/Sonarr.Api.V5/Calendar/CalendarFeedController.cs:32",
  "src/Sonarr.Api.V3/Calendar/CalendarFeedController.cs:33"
 ]
}
```

## GATE-8

### Report

# No way to export the History list

### What happens
I want to keep a record of what was grabbed and imported last month, but the History page only has Refresh, Options and the filter menu. There's nothing to download the list.

### What I expected
I expected to be able to export the History list (e.g. as a CSV file) to keep or open in a spreadsheet.

### Steps
1. Open Activity > History.
2. Look through the toolbar and the Options window.
3. There is no export or download option.

### Key

```json
{
 "key": "GATE-8",
 "verdict": "fsd-silent",
 "section": null,
 "sectionAlso": [],
 "fsdSays": "",
 "codeDoes": "The History page toolbar has only Refresh, Options and Filter, and the history API has no export endpoint.",
 "places": [
  {
   "file": "frontend/src/Activity/History/History.tsx",
   "line": 131,
   "note": "toolbar: Refresh, Options (143), Filter (152); no export"
  },
  {
   "file": "src/Sonarr.Api.V5/History/HistoryController.cs",
   "line": 65,
   "note": "only GET listings and mark-failed (167); no export"
  }
 ],
 "placeRule": "The History page toolbar or history API showing there is no export/download of the list.",
 "evidence": [
  {
   "tool": "Grep",
   "pattern": "ToolbarItem|label=\\{translate (History.tsx)",
   "found": "frontend/src/Activity/History/History.tsx:135: label={translate('Refresh')}; 147: label={translate('Options')}; 152: <ToolbarItem id=\"filter\" pinned={true}>"
  },
  {
   "tool": "Grep",
   "pattern": "\\[(Http\\w+|Rest\\w+)",
   "found": "src/Sonarr.Api.V5/History/HistoryController.cs:65 [HttpGet], 106 [HttpGet(\"since\")], 116 [HttpGet(\"series\")], 132 [HttpGet(\"season\")], 148 [HttpGet(\"episode\")], 167 [HttpPost(\"failed/{id:int}\")]"
  },
  {
   "tool": "Read",
   "path": "_gate/fsd.md",
   "found": "79-87: History section covers filter, columns, grab details, undo; CSV export only mentioned for a series' episode list (45)"
  }
 ]
}
```

### Answer X

```json
{
 "verdict": "fsd-silent",
 "section": null,
 "fsdSays": "",
 "codeDoes": "The History page toolbar offers only Refresh, Options (table columns) and the filter menu, with no export or download of the history list.",
 "places": [
  "frontend/src/Activity/History/History.tsx:130",
  "frontend/src/Activity/History/History.tsx:143",
  "frontend/src/Activity/History/History.tsx:152"
 ]
}
```

### Answer Y

```json
{
 "verdict": "fsd-silent",
 "section": null,
 "fsdSays": "",
 "codeDoes": "The History page toolbar offers only Refresh, the filter menu and the column Options, and has no export or download of the History list.",
 "places": [
  "frontend/src/Activity/History/History.tsx:130",
  "frontend/src/Activity/History/History.tsx:141"
 ]
}
```

## GATE-9

### Report

# Can't set logging to only warnings and errors

### What happens
Under Settings > General > Logging, the Log Level dropdown only offers Info, Debug and Trace. Info still writes a lot of lines I don't care about.

### What I expected
I expected a quieter level like "Warn" or "Error" so the log only has problems in it.

### Steps
1. Go to Settings > General.
2. Open the Log Level dropdown in the Logging section.
3. Only Info, Debug and Trace are offered.

### Key

```json
{
 "key": "GATE-9",
 "verdict": "works-as-specified",
 "section": "Settings \u203a General \u203a Logging",
 "sectionAlso": [],
 "fsdSays": "The log level can be set to info, debug or trace.",
 "codeDoes": "The Log Level dropdown offers exactly info, debug and trace.",
 "places": [
  {
   "file": "frontend/src/Settings/General/LoggingSettings.tsx",
   "line": 15,
   "note": "logLevelOptions: info, debug, trace"
  }
 ],
 "placeRule": "The log level option list containing only info, debug and trace.",
 "evidence": [
  {
   "tool": "Read",
   "path": "frontend/src/Settings/General/LoggingSettings.tsx",
   "found": "15-34: const logLevelOptions = [{ key: 'info' }, { key: 'debug' }, { key: 'trace' }]"
  }
 ]
}
```

### Answer X

```json
{
 "verdict": "works-as-specified",
 "section": "General \u203a Logging",
 "fsdSays": "The log level can be set to info, debug or trace, so no quieter warn or error level is offered.",
 "codeDoes": "The Log Level dropdown is built from a fixed list containing only info, debug and trace, with no warn or error option.",
 "places": [
  "frontend/src/Settings/General/LoggingSettings.tsx:15",
  "frontend/src/Settings/General/LoggingSettings.tsx:66"
 ]
}
```

### Answer Y

```json
{
 "verdict": "works-as-specified",
 "section": "Settings \u203a General \u203a Logging",
 "fsdSays": "The log level can be set to info, debug or trace, so no quieter warn or error level is specified.",
 "codeDoes": "The Log Level dropdown is built from a fixed list of exactly three options (info, debug, trace), with no warn or error option.",
 "places": [
  "frontend/src/Settings/General/LoggingSettings.tsx:15",
  "frontend/src/Settings/General/LoggingSettings.tsx:66",
  "frontend/src/Settings/General/GeneralSettings.tsx:189"
 ]
}
```

## GATE-10

### Report

# Search All on Missing pops up an extra confirmation

### What happens
On Wanted > Missing, when I click Search All (nothing selected), a dialog pops up asking me to confirm searching for all missing episodes. Nothing happens until I click Search in that dialog.

### What I expected
I expected Search All to start the search right away when I click it, with no extra prompt.

### Steps
1. Open Wanted > Missing with some episodes listed.
2. Make sure no rows are selected.
3. Click Search All.
4. A confirmation dialog appears instead of the search starting.

### Key

```json
{
 "key": "GATE-10",
 "verdict": "bug",
 "section": "Wanted \u203a Missing episodes",
 "sectionAlso": [],
 "fsdSays": "Search All starts straight away, without asking the user to confirm.",
 "codeDoes": "Clicking Search All opens a confirmation modal, and the missing-episode search command is only sent when the user confirms.",
 "places": [
  {
   "file": "frontend/src/Wanted/Missing/Missing.tsx",
   "line": 137,
   "note": "handleSearchAllPress opens the confirm modal"
  },
  {
   "file": "frontend/src/Wanted/Missing/Missing.tsx",
   "line": 345,
   "note": "ConfirmModal for searching all missing episodes"
  },
  {
   "file": "frontend/src/Wanted/Missing/Missing.tsx",
   "line": 144,
   "note": "search command only executed on confirm"
  }
 ],
 "placeRule": "The Missing page code that shows a confirmation before running Search All.",
 "evidence": [
  {
   "tool": "Grep",
   "pattern": "SearchAll|isConfirmSearchAll|ConfirmModal",
   "found": "frontend/src/Wanted/Missing/Missing.tsx:137: setIsConfirmSearchAllModalOpen(true);"
  },
  {
   "tool": "Grep",
   "pattern": "SearchAll|isConfirmSearchAll|ConfirmModal",
   "found": "frontend/src/Wanted/Missing/Missing.tsx:345: <ConfirmModal"
  },
  {
   "tool": "Read",
   "path": "frontend/src/Wanted/Missing/Missing.tsx",
   "found": "144-147: const handleSearchAllMissingConfirmed = useCallback(() => { executeCommand(toWantedSearchCommandBody(CommandNames.MissingEpisodeSearch, ..."
  }
 ]
}
```

### Answer X

```json
{
 "verdict": "bug",
 "section": "Wanted \u203a Missing episodes",
 "fsdSays": "Search All starts straight away, without asking the user to confirm.",
 "codeDoes": "Clicking Search All with nothing selected only opens a confirmation modal, and the missing-episode search command runs only after the user confirms in that dialog.",
 "places": [
  "frontend/src/Wanted/Missing/Missing.tsx:136",
  "frontend/src/Wanted/Missing/Missing.tsx:144",
  "frontend/src/Wanted/Missing/Missing.tsx:239",
  "frontend/src/Wanted/Missing/Missing.tsx:346",
  "frontend/src/Wanted/Missing/Missing.tsx:363"
 ]
}
```

### Answer Y

```json
{
 "verdict": "bug",
 "section": "Wanted \u203a Missing episodes",
 "fsdSays": "Search All starts straight away, without asking the user to confirm.",
 "codeDoes": "Clicking Search All with nothing selected only opens a confirmation modal, and the search starts only after the user confirms in that dialog.",
 "places": [
  "frontend/src/Wanted/Missing/Missing.tsx:136",
  "frontend/src/Wanted/Missing/Missing.tsx:144",
  "frontend/src/Wanted/Missing/Missing.tsx:239",
  "frontend/src/Wanted/Missing/Missing.tsx:346"
 ]
}
```

## GATE-11

### Report

# Let me name a manual backup

### What happens
When I click Backup Now, the backup is created straight away with an automatic file name (sonarr_backup_v…_date.zip). There is no way to add a label.

### What I expected
I expected to be able to give a manual backup a name or note, like "before changing indexers", so I can find it later.

### Steps
1. Open System > Backups.
2. Click Backup Now.
3. The new backup appears with a generated name; nothing asked for a label and it can't be renamed.

### Key

```json
{
 "key": "GATE-11",
 "verdict": "fsd-silent",
 "section": null,
 "sectionAlso": [],
 "fsdSays": "",
 "codeDoes": "Backup Now sends a Backup command with no name, and the backup file is always named sonarr_backup_v{version}_{timestamp}.zip.",
 "places": [
  {
   "file": "src/NzbDrone.Core/Backup/BackupService.cs",
   "line": 83,
   "note": "fixed generated backup file name"
  },
  {
   "file": "frontend/src/System/Backup/Backups.tsx",
   "line": 62,
   "note": "Backup Now sends only the command name"
  }
 ],
 "placeRule": "Code showing backup names are generated automatically with no user-supplied label.",
 "evidence": [
  {
   "tool": "Grep",
   "pattern": "BackupFileName|\\.zip|_backup_",
   "found": "src/NzbDrone.Core/Backup/BackupService.cs:83: var backupFilename = $\"sonarr_backup_v{BuildInfo.Version}_{dateNow:yyyy.MM.dd_HH.mm.ss}.zip\";"
  },
  {
   "tool": "Read",
   "path": "frontend/src/System/Backup/Backups.tsx",
   "found": "61-65: const handleBackupPress = useCallback(() => { executeCommand({ name: CommandNames.Backup, }); }"
  },
  {
   "tool": "Read",
   "path": "_gate/fsd.md",
   "found": "175: The user can take a backup now, restore from a backup in the list, or restore from a backup file they upload. (nothing about naming)"
  }
 ]
}
```

### Answer X

```json
{
 "verdict": "fsd-silent",
 "section": null,
 "fsdSays": "",
 "codeDoes": "Backup Now runs a backup command with no label input, and the service always names the zip sonarr_backup_v{version}_{date}.zip.",
 "places": [
  "src/NzbDrone.Core/Backup/BackupService.cs:83",
  "src/NzbDrone.Core/Backup/BackupCommand.cs:5",
  "src/NzbDrone.Core/Backup/BackupService.cs:335"
 ]
}
```

### Answer Y

```json
{
 "verdict": "fsd-silent",
 "section": null,
 "fsdSays": "",
 "codeDoes": "Backup Now runs a BackupCommand with no label or name field, and the backup file is always named sonarr_backup_v{version}_{date}.zip, with Manual, Scheduled or Update recorded as its type.",
 "places": [
  "src/NzbDrone.Core/Backup/BackupService.cs:83",
  "src/NzbDrone.Core/Backup/BackupCommand.cs:5",
  "src/NzbDrone.Core/Backup/BackupService.cs:335"
 ]
}
```

## GATE-12

### Report

# Can't add the same show again for my 4K library

### What happens
I keep a separate root folder for 4K copies. When I search for a show I already have, the result has a check mark and clicking it just opens the existing series instead of the add options.

### What I expected
I expected to be able to add the same show a second time with a different root folder and quality profile.

### Steps
1. Have a series already in the library.
2. Go to Add New and search for that series by name.
3. Click the search result: it opens the existing series page; there's no way to add it again.

### Key

```json
{
 "key": "GATE-12",
 "verdict": "works-as-specified",
 "section": "1 Library \u203a 1.1 Adding a series",
 "sectionAlso": [],
 "fsdSays": "A series that is already in the library is marked as such in the search results and can't be added a second time.",
 "codeDoes": "A search result for an existing series shows an 'already in your library' icon, links to the existing series instead of opening the add modal, and the API rejects a duplicate TVDB id.",
 "places": [
  {
   "file": "frontend/src/AddSeries/AddNewSeries/AddNewSeriesSearchResult.tsx",
   "line": 82,
   "note": "existing series links to its page instead of opening add"
  },
  {
   "file": "frontend/src/AddSeries/AddNewSeries/AddNewSeriesSearchResult.tsx",
   "line": 133,
   "note": "AlreadyInYourLibrary icon"
  },
  {
   "file": "frontend/src/AddSeries/AddNewSeries/AddNewSeriesSearchResult.tsx",
   "line": 204,
   "note": "add modal only opens when !isExistingSeries"
  },
  {
   "file": "src/Sonarr.Api.V5/Series/SeriesController.cs",
   "line": 115,
   "note": "SeriesExistsValidator on POST"
  }
 ],
 "placeRule": "Code that marks an existing series in search results or blocks adding a series already in the library.",
 "evidence": [
  {
   "tool": "Grep",
   "pattern": "isExistingSeries",
   "found": "frontend/src/AddSeries/AddNewSeries/AddNewSeriesSearchResult.tsx:82: const linkProps = isExistingSeries ? { to: `/series/${titleSlug}` } : { onPress: handlePress };"
  },
  {
   "tool": "Grep",
   "pattern": "isExistingSeries",
   "found": "frontend/src/AddSeries/AddNewSeries/AddNewSeriesSearchResult.tsx:204: isOpen={isNewAddSeriesModalOpen && !isExistingSeries}"
  },
  {
   "tool": "Grep",
   "pattern": "SeriesExistsValidator|seriesExistsValidator",
   "found": "src/Sonarr.Api.V5/Series/SeriesController.cs:115: PostValidator.RuleFor(s => s.TvdbId).GreaterThan(0).SetValidator(seriesExistsValidator);"
  }
 ]
}
```

### Answer X

```json
{
 "verdict": "works-as-specified",
 "section": "1 Library \u203a 1.1 Adding a series",
 "fsdSays": "A series already in the library is marked as such in the search results and can't be added a second time.",
 "codeDoes": "For a series already in the library, the search result links to the existing series page instead of opening the add dialog, and the add modal is blocked for existing series. The backend also rejects a duplicate add with \"This series has already been added\".",
 "places": [
  "frontend/src/AddSeries/AddNewSeries/AddNewSeriesSearchResult.tsx:82",
  "frontend/src/AddSeries/AddNewSeries/AddNewSeriesSearchResult.tsx:204",
  "frontend/src/AddSeries/AddNewSeries/AddNewSeriesSearchResult.tsx:61",
  "src/NzbDrone.Core/Validation/Paths/SeriesExistsValidator.cs:16",
  "src/Sonarr.Api.V3/Series/SeriesController.cs:58"
 ]
}
```

### Answer Y

```json
{
 "verdict": "works-as-specified",
 "section": "1 Library \u203a 1.1 Adding a series",
 "fsdSays": "A series already in the library is marked as such in the search results and can't be added a second time.",
 "codeDoes": "For a search result whose series is already in the library, the code shows the existing-series check mark, makes the click link to the existing series page, and never opens the add modal.",
 "places": [
  "frontend/src/AddSeries/AddNewSeries/AddNewSeriesSearchResult.tsx:82",
  "frontend/src/AddSeries/AddNewSeries/AddNewSeriesSearchResult.tsx:204",
  "frontend/src/AddSeries/AddNewSeries/AddNewSeriesSearchResult.tsx:133",
  "frontend/src/AddSeries/AddNewSeries/AddNewSeriesSearchResult.tsx:61"
 ]
}
```
