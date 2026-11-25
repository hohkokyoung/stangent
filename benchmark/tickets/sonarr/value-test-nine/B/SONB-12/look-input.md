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

# The ticket: SONB-12

- **steps:** This path is only exercised when a download has lost its tracked-download linkage (e.g. after a downloader hiccup, or the download client entry expiring) and Sonarr falls back to pure folder/file-name matching for import. With a tracked download that's still linked to its original grab, the queue's own `RemoteEpisode.Series` is used instead and this bug never triggers — which is likely why it's gone unnoticed.
  
  1. Have Sonarr lose the tracked-download link for a completed download (in our case: multiple downloader restarts during an unrelated outage).
  2. Call `GET /api/v3/manualimport?folder=<path to the completed download folder>` for a release whose _file name_ doesn't parse as cleanly as its _folder name_ (e.g. folder `Trigger Point S04E01 1080p ITV WEB-DL AAC2 0 H 264-playWEB EZTV`, file `Trigger Point S04E01 1080p ITV WEB-DL AAC2 0 H 264-playWEB[EZTVx.to].mkv`).
  3. Response comes back with `"series": null` and `"rejections": [{"reason": "Unknown Series", "type": "permanent"}]`, even though the series ("Trigger Point") exists, is monitored, and `GET /api/v3/episode?seriesId=<id>` returns the correct episode.
- **expected:** The folder-name lookup's result should be used when it succeeds, the same way the immediately-following lookup is:
  
  ```csharp
  if (series == null)
  {
      _parsingService.GetSeries(relativeFile.Split('\\', '/')[0]);   // <-- result discarded
  }
  
  if (series == null)
  {
      series = _parsingService.GetSeries(relativeFile);              // <-- only this one is used
  }
  ```
  
  https://github.com/Sonarr/Sonarr/blob/v4.0.19.3009/src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs#L305-L309
  
  The fix looks like a one-line change:
  
  ```csharp
  if (series == null)
  {
      series = _parsingService.GetSeries(relativeFile.Split('\\', '/')[0]);
  }
  ```
- **actual:** _not given_
- **version:** Sonarr version: 4.0.16.2944 (confirmed the same code is still present, unchanged, in the latest tag as of this report: 4.0.19.3009)
- **environment:** * Sonarr version: 4.0.16.2944 (confirmed the same code is still present, unchanged, in the latest tag as of this report: 4.0.19.3009)
  * Docker: `lscr.io/linuxserver/sonarr`
  * Reproduced via direct API calls (`/api/v3/manualimport`, `/api/v3/parse`, `/api/v3/episode`) to rule out a UI-side issue — confirmed the series/episode data itself is valid and the parser correctly extracts series/season/episode from the file name via `/api/v3/parse`; the bug is specifically in the lookup-and-discard in `ManualImportService`.
  
  Traced this while debugging a batch of stuck "Unknown Series" imports after an unrelated infrastructure incident dropped several downloads' tracked-download links. Happy to provide more repro detail if useful.

## summary

````text
Manual Import: series lookup by folder name discards its result, causing false 'Unknown Series' rejections
````

## description

````text
**Describe the bug**

`ManualImportService.ProcessFile` silently discards the result of its first (folder-name-based) series lookup, so that lookup never actually contributes to matching. Manual import / `DownloadedEpisodesScan` then falls through to a second lookup that parses the _entire relative path_ (subfolder + filename) instead of the clean folder name — which is a much noisier string to parse, and fails for a number of otherwise well-formed release names, rejecting the item as "Unknown Series" even though the series is present, monitored, and its episode data is intact.

**To Reproduce**

This path is only exercised when a download has lost its tracked-download linkage (e.g. after a downloader hiccup, or the download client entry expiring) and Sonarr falls back to pure folder/file-name matching for import. With a tracked download that's still linked to its original grab, the queue's own `RemoteEpisode.Series` is used instead and this bug never triggers — which is likely why it's gone unnoticed.

1. Have Sonarr lose the tracked-download link for a completed download (in our case: multiple downloader restarts during an unrelated outage).
2. Call `GET /api/v3/manualimport?folder=<path to the completed download folder>` for a release whose _file name_ doesn't parse as cleanly as its _folder name_ (e.g. folder `Trigger Point S04E01 1080p ITV WEB-DL AAC2 0 H 264-playWEB EZTV`, file `Trigger Point S04E01 1080p ITV WEB-DL AAC2 0 H 264-playWEB[EZTVx.to].mkv`).
3. Response comes back with `"series": null` and `"rejections": [{"reason": "Unknown Series", "type": "permanent"}]`, even though the series ("Trigger Point") exists, is monitored, and `GET /api/v3/episode?seriesId=<id>` returns the correct episode.

**Expected behavior**

The folder-name lookup's result should be used when it succeeds, the same way the immediately-following lookup is:

```csharp
if (series == null)
{
    _parsingService.GetSeries(relativeFile.Split('\\', '/')[0]);   // <-- result discarded
}

if (series == null)
{
    series = _parsingService.GetSeries(relativeFile);              // <-- only this one is used
}
```

https://github.com/Sonarr/Sonarr/blob/v4.0.19.3009/src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs#L305-L309

The fix looks like a one-line change:

```csharp
if (series == null)
{
    series = _parsingService.GetSeries(relativeFile.Split('\\', '/')[0]);
}
```

**Environment**

* Sonarr version: 4.0.16.2944 (confirmed the same code is still present, unchanged, in the latest tag as of this report: 4.0.19.3009)
* Docker: `lscr.io/linuxserver/sonarr`
* Reproduced via direct API calls (`/api/v3/manualimport`, `/api/v3/parse`, `/api/v3/episode`) to rule out a UI-side issue — confirmed the series/episode data itself is valid and the parser correctly extracts series/season/episode from the file name via `/api/v3/parse`; the bug is specifically in the lookup-and-discard in `ManualImportService`.

Traced this while debugging a batch of stuck "Unknown Series" imports after an unrelated infrastructure incident dropped several downloads' tracked-download links. Happy to provide more repro detail if useful.
````

# The failing test your fix turns green

- `NzbDrone.Api.Test.ManualImportServiceFolderLookupFixture.should_use_series_found_by_folder_name_when_full_relative_path_lookup_fails` in `src/NzbDrone.Api.Test/ManualImportServiceFolderLookupFixture.cs`

# Your change (SONB-12)

Passing every check, uncommitted in your current folder:

```diff
diff --git a/src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs b/src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs
index 89b447e5a9..27178a524d 100644
--- a/src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs
+++ b/src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs
@@ -307,7 +307,7 @@ private ManualImportItem ProcessFile(string rootFolder, string baseFolder, strin
 
                 if (series == null)
                 {
-                    _parsingService.GetSeries(relativeFile.Split('\\', '/')[0]);
+                    series = _parsingService.GetSeries(relativeFile.Split('\\', '/')[0]);
                 }
 
                 if (series == null)

```

# The places to look at

Where the ticket's value may go (🟡: the graph records calls, not which argument carries what) and your change didn't touch. Answer each.

| place | where | how the value gets there | leaves the app here |
|---|---|---|---|
| V1 `ManualImportService._parsingService` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs` lines 33–33 | the data the starting point holds |  |
| V2 `ManualImportService.ctor` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs` lines 48–79 | reads `ManualImportService._parsingService` |  |
| V4 `ManualImportService.ProcessFolder` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs` lines 236–299 | reads `ManualImportService._parsingService` |  |
| V5 `DiskProviderBase.GetFileSize` | `src/NzbDrone.Common/Disk/DiskProviderBase.cs` lines 183–213 | `ManualImportService.ProcessFile` calls it with the value (through `IDiskProvider.GetFileSize`) |  |
| V6 `PathExtensions.GetRelativePath` | `src/NzbDrone.Common/Extensions/PathExtensions.cs` lines 85–93 | `ManualImportService.ProcessFile` calls it with the value |  |
| V7 `ImportDecisionMaker.GetImportDecisions` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/ImportDecisionMaker.cs` lines 64–67 | `ManualImportService.ProcessFile` calls it with the value (through `IMakeImportDecision.GetImportDecisions`) |  |
| V8 `ImportDecision.ctor` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/ImportDecision.cs` lines 15–19 | `ManualImportService.ProcessFile` calls it with the value |  |
| V9 `ImportRejection.ctor` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/ImportRejection.cs` lines 7–10 | `ManualImportService.ProcessFile` calls it with the value |  |
| V10 `ManualImportService.GetTrackedDownload` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs` lines 402–412 | `ManualImportService.ProcessFile` calls it with the value |  |
| V11 `ManualImportService.MapItem` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs` lines 414–463 | `ManualImportService.ProcessFile` calls it with the value |  |
| V12 `ManualImportService.SceneSource` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs` lines 397–400 | `ManualImportService.ProcessFile` calls it with the value |  |
| V13 `ParsingService.GetSeries` | `src/NzbDrone.Core/Parser/ParsingService.cs` lines 43–73 | `ManualImportService.ProcessFile` calls it with the value (through `IParsingService.GetSeries`) |  |
| V14 `LanguageParser.ParseLanguages` | `src/NzbDrone.Core/Parser/LanguageParser.cs` lines 40–227 | `ManualImportService.ProcessFile` calls it with the value (a helper called from 57 places: not walked on) |  |
| V15 `Parser.ParsePath` | `src/NzbDrone.Core/Parser/Parser.cs` lines 573–655 | `ManualImportService.ProcessFile` calls it with the value |  |
| V16 `SeriesService.GetSeries` | `src/NzbDrone.Core/Tv/SeriesService.cs` lines 64–67 | `ManualImportService.ProcessFolder` calls it with the value (through `ISeriesService.GetSeries`) | reads the table `Series` (the value may be in the query) |
| V17 `SeriesRepository.FindByTitle` | `src/NzbDrone.Core/Tv/SeriesRepository.cs` lines 37–45 | `SeriesService.FindByTitle` calls it with the value (through `ISeriesRepository.FindByTitle`) | reads the table `Series` (the value may be in the query) |
| V18 `EpisodeService.GetEpisodes` | `src/NzbDrone.Core/Tv/EpisodeService.cs` lines 69–72 | `ManualImportService.ReprocessItem` calls it with the value (through `IEpisodeService.GetEpisodes`) | reads the table `Episodes` (the value may be in the query) |
| V19 `SeriesRepository.FindByTitle` | `src/NzbDrone.Core/Tv/SeriesRepository.cs` lines 47–54 | `SeriesService.FindByTitle` calls it with the value (through `ISeriesRepository.FindByTitle`) | reads the table `Series` (the value may be in the query) |
| V20 `SeriesRepository.FindByTvdbId` | `src/NzbDrone.Core/Tv/SeriesRepository.cs` lines 68–71 | `SeriesService.FindByTvdbId` calls it with the value (through `ISeriesRepository.FindByTvdbId`) | reads the table `Series` (the value may be in the query) |
| V21 `MediaFileRepository.GetFilesBySeries` | `src/NzbDrone.Core/MediaFiles/MediaFileRepository.cs` lines 25–28 | `MediaFileService.GetFilesBySeries` calls it with the value (through `IMediaFileRepository.GetFilesBySeries`) | reads the table `EpisodeFiles` (the value may be in the query) |

# Where you work

Your current folder is the worktree, with your fix in it.

| what | command |
|---|---|
| build | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` |
| run tests | `dotnet test 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' …` |
| run tests | `dotnet test --project 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' …` |

# Your limits

- At most 15 turns and $0.44 for this look.
- Edit only files in your current folder; never the failing test, `.stangent/`, `.git/` or `stangent.yaml`. Don't commit.

# Your previous answer (retry)

Any edits are still in your folder: list every file you've edited on this look, on either try, in `changes` again. Code refused the answer:

- places[3] (V5): `not-same` needs `line`, one line of `DiskProviderBase.GetFileSize`'s code (`src/NzbDrone.Common/Disk/DiskProviderBase.cs` lines 183–213) copied word for word, that shows it doesn't have the flaw
- places[4] (V6): `not-same` needs `line`, one line of `PathExtensions.GetRelativePath`'s code (`src/NzbDrone.Common/Extensions/PathExtensions.cs` lines 85–93) copied word for word, that shows it doesn't have the flaw
- places[5] (V7): `not-same` needs `line`, one line of `ImportDecisionMaker.GetImportDecisions`'s code (`src/NzbDrone.Core/MediaFiles/EpisodeImport/ImportDecisionMaker.cs` lines 64–67) copied word for word, that shows it doesn't have the flaw
- places[6] (V8): `not-same` needs `line`, one line of `ImportDecision.ctor`'s code (`src/NzbDrone.Core/MediaFiles/EpisodeImport/ImportDecision.cs` lines 15–19) copied word for word, that shows it doesn't have the flaw
- places[7] (V9): `not-same` needs `line`, one line of `ImportRejection.ctor`'s code (`src/NzbDrone.Core/MediaFiles/EpisodeImport/ImportRejection.cs` lines 7–10) copied word for word, that shows it doesn't have the flaw
- places[8] (V10): `not-same` needs `line`, one line of `ManualImportService.GetTrackedDownload`'s code (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs` lines 402–412) copied word for word, that shows it doesn't have the flaw
- places[9] (V11): `not-same` needs `line`, one line of `ManualImportService.MapItem`'s code (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs` lines 414–463) copied word for word, that shows it doesn't have the flaw
- places[10] (V12): `not-same` needs `line`, one line of `ManualImportService.SceneSource`'s code (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs` lines 397–400) copied word for word, that shows it doesn't have the flaw
- places[12] (V14): `not-same` needs `line`, one line of `LanguageParser.ParseLanguages`'s code (`src/NzbDrone.Core/Parser/LanguageParser.cs` lines 40–227) copied word for word, that shows it doesn't have the flaw
- places[13] (V15): `not-same` needs `line`, one line of `Parser.ParsePath`'s code (`src/NzbDrone.Core/Parser/Parser.cs` lines 573–655) copied word for word, that shows it doesn't have the flaw
- places[14] (V16): `not-same` needs `line`, one line of `SeriesService.GetSeries`'s code (`src/NzbDrone.Core/Tv/SeriesService.cs` lines 64–67) copied word for word, that shows it doesn't have the flaw
- places[15] (V17): `not-same` needs `line`, one line of `SeriesRepository.FindByTitle`'s code (`src/NzbDrone.Core/Tv/SeriesRepository.cs` lines 37–45) copied word for word, that shows it doesn't have the flaw
- places[16] (V18): `not-same` needs `line`, one line of `EpisodeService.GetEpisodes`'s code (`src/NzbDrone.Core/Tv/EpisodeService.cs` lines 69–72) copied word for word, that shows it doesn't have the flaw
- places[17] (V19): `not-same` needs `line`, one line of `SeriesRepository.FindByTitle`'s code (`src/NzbDrone.Core/Tv/SeriesRepository.cs` lines 47–54) copied word for word, that shows it doesn't have the flaw
- places[18] (V20): `not-same` needs `line`, one line of `SeriesRepository.FindByTvdbId`'s code (`src/NzbDrone.Core/Tv/SeriesRepository.cs` lines 68–71) copied word for word, that shows it doesn't have the flaw
- places[19] (V21): `not-same` needs `line`, one line of `MediaFileRepository.GetFilesBySeries`'s code (`src/NzbDrone.Core/MediaFiles/MediaFileRepository.cs` lines 25–28) copied word for word, that shows it doesn't have the flaw

Your answer was:

```json
{"places":[{"place":"V1","answer":"not-same","why":"A field declaration; it holds the service and discards nothing.","line":"private readonly IParsingService _parsingService;"},{"place":"V2","answer":"not-same","why":"The constructor only assigns the injected service.","line":"_parsingService = parsingService;"},{"place":"V4","answer":"not-same","why":"ProcessFolder already assigns the folder-name lookup result to series.","line":"series = _parsingService.GetSeries(directoryInfo.Name);"},{"place":"V5","answer":"not-same","why":"It returns a file size and never does a series lookup."},{"place":"V6","answer":"not-same","why":"It computes a relative path and returns it; no result is discarded."},{"place":"V7","answer":"not-same","why":"It receives the resolved series and returns decisions; it never does the discarded lookup."},{"place":"V8","answer":"not-same","why":"A constructor for a data object."},{"place":"V9","answer":"not-same","why":"A constructor for a data object."},{"place":"V10","answer":"not-same","why":"It looks up the tracked download and returns it."},{"place":"V11","answer":"not-same","why":"It maps a decision to an item and has no series lookup."},{"place":"V12","answer":"not-same","why":"It computes a boolean from its inputs."},{"place":"V13","answer":"not-same","why":"It returns the result of each lookup it makes.","line":"var series = _seriesService.FindByTitle(parsedEpisodeInfo.SeriesTitle);"},{"place":"V14","answer":"not-same","why":"A language parser that returns its result and does no series lookup."},{"place":"V15","answer":"not-same","why":"A path parser that returns its result and does no series lookup."},{"place":"V16","answer":"not-same","why":"A plain repository getter."},{"place":"V17","answer":"not-same","why":"A repository query that returns its result."},{"place":"V18","answer":"not-same","why":"A repository getter."},{"place":"V19","answer":"not-same","why":"A repository query that returns its result."},{"place":"V20","answer":"not-same","why":"A repository query that returns its result."},{"place":"V21","answer":"not-same","why":"A repository query that returns its result."}],"changes":[]}

```

