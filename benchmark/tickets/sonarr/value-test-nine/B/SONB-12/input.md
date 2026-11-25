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

# Where the work likely starts

The file finder's guess from the ticket, not checked; the cause may be elsewhere.

- `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs`

# Where the value goes (D458)

From the data the starting points hold, forward: what reads it, what those readers call with it, up to 5 steps, stopping where it leaves the app. Every place after the start is 🟡 "may carry the value": the graph records calls, not which argument carries what. A change to how the value is handled may be needed at any of them, not only at the first.

| place | where | how it gets there | leaves the app here |
|---|---|---|---|
| ✅ V1 `ManualImportService._parsingService` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs:33` | the data the starting point holds |  |
| 🟡 V2 `ManualImportService.ctor` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs:48` | reads `ManualImportService._parsingService` (from V1) |  |
| 🟡 V3 `ManualImportService.ProcessFile` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs:301` | reads `ManualImportService._parsingService` (from V1) |  |
| 🟡 V4 `ManualImportService.ProcessFolder` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs:236` | reads `ManualImportService._parsingService` (from V1) |  |
| 🟡 V5 `DiskProviderBase.GetFileSize` | `src/NzbDrone.Common/Disk/DiskProviderBase.cs:183` | `ManualImportService.ProcessFile` calls it with the value (through `IDiskProvider.GetFileSize`) (from V3) |  |
| 🟡 V6 `PathExtensions.GetRelativePath` | `src/NzbDrone.Common/Extensions/PathExtensions.cs:85` | `ManualImportService.ProcessFile` calls it with the value (from V3) |  |
| 🟡 V7 `ImportDecisionMaker.GetImportDecisions` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/ImportDecisionMaker.cs:64` | `ManualImportService.ProcessFile` calls it with the value (through `IMakeImportDecision.GetImportDecisions`) (from V3) |  |
| 🟡 V8 `ImportDecision.ctor` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/ImportDecision.cs:15` | `ManualImportService.ProcessFile` calls it with the value (from V3) |  |
| 🟡 V9 `ImportRejection.ctor` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/ImportRejection.cs:7` | `ManualImportService.ProcessFile` calls it with the value (from V3) |  |
| 🟡 V10 `ManualImportService.GetTrackedDownload` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs:402` | `ManualImportService.ProcessFile` calls it with the value (from V3) |  |
| 🟡 V11 `ManualImportService.MapItem` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs:414` | `ManualImportService.ProcessFile` calls it with the value (from V3) |  |
| 🟡 V12 `ManualImportService.SceneSource` | `src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportService.cs:397` | `ManualImportService.ProcessFile` calls it with the value (from V3) |  |
| 🟡 V13 `ParsingService.GetSeries` | `src/NzbDrone.Core/Parser/ParsingService.cs:43` | `ManualImportService.ProcessFile` calls it with the value (through `IParsingService.GetSeries`) (from V3) |  |
| 🟡 V14 `LanguageParser.ParseLanguages` | `src/NzbDrone.Core/Parser/LanguageParser.cs:40` | `ManualImportService.ProcessFile` calls it with the value (a helper called from 57 places: not walked on) (from V3) |  |
| 🟡 V15 `Parser.ParsePath` | `src/NzbDrone.Core/Parser/Parser.cs:573` | `ManualImportService.ProcessFile` calls it with the value (from V3) |  |
| 🟡 V16 `SeriesService.GetSeries` | `src/NzbDrone.Core/Tv/SeriesService.cs:64` | `ManualImportService.ProcessFolder` calls it with the value (through `ISeriesService.GetSeries`) (from V4) | reads the table `Series` (the value may be in the query) |
| 🟡 V17 `SeriesRepository.FindByTitle` | `src/NzbDrone.Core/Tv/SeriesRepository.cs:37` | `SeriesService.FindByTitle` calls it with the value (through `ISeriesRepository.FindByTitle`) (from `SeriesService.FindByTitle`, past the cap) | reads the table `Series` (the value may be in the query) |
| 🟡 V18 `EpisodeService.GetEpisodes` | `src/NzbDrone.Core/Tv/EpisodeService.cs:69` | `ManualImportService.ReprocessItem` calls it with the value (through `IEpisodeService.GetEpisodes`) (from `ManualImportService.ReprocessItem`, past the cap) | reads the table `Episodes` (the value may be in the query) |
| 🟡 V19 `SeriesRepository.FindByTitle` | `src/NzbDrone.Core/Tv/SeriesRepository.cs:47` | `SeriesService.FindByTitle` calls it with the value (through `ISeriesRepository.FindByTitle`) (from `SeriesService.FindByTitle`, past the cap) | reads the table `Series` (the value may be in the query) |
| 🟡 V20 `SeriesRepository.FindByTvdbId` | `src/NzbDrone.Core/Tv/SeriesRepository.cs:68` | `SeriesService.FindByTvdbId` calls it with the value (through `ISeriesRepository.FindByTvdbId`) (from `SeriesService.FindByTvdbId`, past the cap) | reads the table `Series` (the value may be in the query) |
| 🟡 V21 `MediaFileRepository.GetFilesBySeries` | `src/NzbDrone.Core/MediaFiles/MediaFileRepository.cs:25` | `MediaFileService.GetFilesBySeries` calls it with the value (through `IMediaFileRepository.GetFilesBySeries`) (from `MediaFileService.GetFilesBySeries`, past the cap) | reads the table `EpisodeFiles` (the value may be in the query) |

- 94 more place(s) within 5 steps past the cap of 15 (where the value leaves the app is always listed): `stangent graph value <id>` lists them all.
- 27 place(s) one step past the last one walked, not listed.
- 2 call(s) to a member with more than 3 implementations: listed, not followed.
- 5 call(s) into code the graph doesn't hold (a library), not followed.
- 9 call(s) to a method taking no argument, left out: the value can't go in as one.

# The failing test

`NzbDrone.Api.Test.ManualImportServiceFolderLookupFixture.should_use_series_found_by_folder_name_when_full_relative_path_lookup_fails` in `src/NzbDrone.Api.Test/ManualImportServiceFolderLookupFixture.cs`, committed on this branch before you started. **Don't edit it.**

```csharp
using System.Collections.Generic;
using System.Linq;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Download;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.EpisodeImport;
using NzbDrone.Core.MediaFiles.EpisodeImport.Manual;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Api.Test
{
    [TestFixture]
    public class ManualImportServiceFolderLookupFixture : TestBase<ManualImportService>
    {
        [Test]
        public void should_use_series_found_by_folder_name_when_full_relative_path_lookup_fails()
        {
            var root = "/downloads".AsOsAgnostic();
            var folderName = "Trigger Point S04E01 1080p ITV WEB-DL AAC2 0 H 264-playWEB EZTV";
            var file = System.IO.Path.Combine(root, folderName, "Trigger Point S04E01 1080p ITV WEB-DL AAC2 0 H 264-playWEB[EZTVx.to].mkv");
            var series = new Series { Id = 1, Title = "Trigger Point", Path = "/tv/Trigger Point".AsOsAgnostic() };

            Mocker.GetMock<NzbDrone.Common.Disk.IDiskProvider>()
                  .Setup(s => s.FolderExists(root))
                  .Returns(true);

            Mocker.GetMock<IDiskScanService>()
                  .Setup(s => s.GetVideoFiles(root, false))
                  .Returns(new[] { file });

            Mocker.GetMock<IDiskScanService>()
                  .Setup(s => s.FilterPaths(root, It.IsAny<IEnumerable<string>>(), It.IsAny<bool>()))
                  .Returns<string, IEnumerable<string>, bool>((b, f, e) => f.ToList());

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.GetSeries(folderName))
                  .Returns(series);

            Mocker.GetMock<IMakeImportDecision>()
                  .Setup(s => s.GetImportDecisions(It.IsAny<List<string>>(), It.IsAny<Series>(), It.IsAny<DownloadClientItem>(), It.IsAny<ParsedEpisodeInfo>(), It.IsAny<ParsedEpisodeInfo>(), It.IsAny<bool>()))
                  .Returns(new List<ImportDecision>());

            var items = Subject.GetMediaFiles(root, null, null, false);

            Assert.That(items.SelectMany(i => i.Rejections).Select(r => r.Reason), Does.Not.Contain(ImportRejectionReason.UnknownSeries));
        }
    }
}
```

How it failed on the unchanged code:

````text
  Assert.That(items.SelectMany(i => i.Rejections).Select(r => r.Reason), Does.Not.Contain(ImportRejectionReason.UnknownSeries))
  Expected: not some item equal to UnknownSeries
  But was:  < UnknownSeries >

````

# Where you work

Your current folder is the worktree: edit the repo's source there and nowhere else.

| what | command |
|---|---|
| build | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` |
| run tests | `dotnet test 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' …` |
| run tests | `dotnet test --project 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' …` |

# Your limits

- At most 30 turns and $1 for this call; stopping at the cap stops the ticket (D348).
- Edit only files in your current folder; never the failing test, `.stangent/`, `.git/` or `stangent.yaml`.
- Run only the commands above. Don't commit, push or open a pull request.
