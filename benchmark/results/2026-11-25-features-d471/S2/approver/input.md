You stand in for the developer who approves a feature's acceptance tests before anything is built (D426). A test writer
wrote them from the ticket below; code has already checked that each one fails today on its own assertion, for the
reason it names. What code can't tell, and what you judge, is whether these tests capture what the ticket asks for.

For each test, answer **keep** or **change**:

- **keep** when the test checks behaviour the ticket asks for, in a way that would pass once the feature is built as
  the ticket describes it.
- **change** when it checks something the ticket doesn't ask for, asks for less or more than the ticket, or pins a
  detail the ticket leaves open (an exact message, a name or format nobody asked for). Say plainly what should change,
  in one or two sentences a test writer can act on, **in the `change` field** (`why` says why).

Under `missing`, list anything the ticket clearly asks for that no test shows (leave it empty when nothing is missing).

**Where the value goes (D458).** The tests come with a list of the places the code graph says the ticket's value
reaches, and the test writer's answer for each: the test that shows it, or why it's "not needed". Read the "not needed"
answers. A place the feature must also change for the ticket to work, waved off as not needed, is missing: list it under
`missing`, saying what should be shown there (example: the ticket says prices keep two decimals; a test shows the cart
total keeps them, but the place that writes the total onto the invoice is "not needed": list "a test that the invoice
total keeps two decimals"). A place that truly doesn't touch what the ticket asks for stays as it is.
Judge from the ticket and the tests only: you have no tools, and nothing else is shown to you. Don't ask questions;
answer every test by its number, once. Return your answer as your structured output.

# The ticket: FEAT-2

## Summary

````text
Try To Detect Source Quality from Metadata
````

## Description

````text
**Describe the problem**
In cases where media source quality is not explicitly specified by the title or filename, Sonarr currently seems to detect resolution on import and assign the lowest source quality (HDTV/SDTV).  So an unmarked 720p episode would be imported as HDTV-720p


**Describe any solutions you think might work**
I've noticed that sometimes there are indications of the source quality in the metadata of the file.  Can Sonarr use the same logic it would use to detect source quality from a filename or title, but also search the metadata?  

An example snippet is included below where it has assigned HDTV-720p, but from the metadata it could detect that it is WEB-DL.  The tag is found in the Movie Name metadata tag most often in my experience


**Additional context**

> $ mediainfo 3x08-The\ Hero\ \[HDTV-720p\]\[x265\].mkv 
> General
> Complete name                            : 3x08-The Hero [HDTV-720p][x265].mkv
> Format                                   : Matroska
> ...
> Overall bit rate                         : 4 351 kb/s
> Movie name                               : Nathan for You S03E08 The Hero 720p WEB-DL DD+2 0

````

## Comments

### approver stand-in (benchmark/features, D471) (comment bench-q1)

````text
**Before acceptance tests can be written for FEAT-2, the test writer needs these answered.** The ticket doesn't say, so each question has a proposed answer.

1. MediaInfoModel has no field for the file's title/Movie name tag today, so a test cannot set it without a new property. Should the test supply the tag by a new string property `MediaInfoModel.Title`, or through the existing `RawStreamData` ffprobe JSON (format tags title)?
   - Proposed: Use a new `MediaInfoModel.Title` string property; tests set Title and call AugmentQualityFromMediaInfo.AugmentQuality.
   - About: “The tag is found in the Movie Name metadata tag most often in my experience”
2. When the Movie name tag says e.g. '720p WEB-DL' and the resolution also comes from the video dimensions, should AugmentQuality return the source (WEB-DL) from the tag together with the resolution from the dimensions, and return resolution only when the tag has no source?
   - Proposed: Yes: result has Source=Web with Confidence.MediaInfo and Resolution from the dimensions; a title with no recognizable source keeps today's resolution-only result.
   - About: “Can Sonarr use the same logic it would use to detect source quality from a filename or title, but also search the metadata?”

Reply in a comment, one line per answer: `Answer 1: yes` takes the proposed answer, `Answer 1: <your answer>` gives your own, and `Answers: yes to all` takes every proposal. Any other reply is read as your answer in your own words.

````

### Developer stand-in (benchmark, D471: knows the developers' commit, biased toward the key) (comment bench-a1)

````text
Answer 1: Use a new string property MediaInfoModel.Title. Tests set Title directly on the model and call AugmentQuality. The video file reader fills it from ffprobe's format title tag. It isn't persisted with the stored media info (JSON-ignored), so tests shouldn't rely on RawStreamData.
Answer 2: Yes. If the trimmed title parses to a known source from the name, e.g. '720p WEB-DL' gives Web, the result has that source with Confidence.MediaInfo, and resolution still comes from the dimensions. If the title is null, blank or has no recognizable source, the source stays Unknown with default confidence, as today.

````

# The acceptance tests

# Acceptance tests for FEAT-2 (written)

Written from the answers in the ticket's Jira comments bench-a1, by Developer stand-in (benchmark, D471: knows the developers' commit, biased toward the key) (D471).

No browser level here for this code.

## Where the value goes (D458)

The places the graph says the value may reach (🟡: it records calls, not which argument carries what), each answered by the test writer. Check that the places this feature must change have a test.

- **V1** `LocalEpisode.MediaInfo` (`src/NzbDrone.Core/Parser/Model/LocalEpisode.cs:28`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoTitleFixture.should_detect_web_source_from_title_tag_and_keep_resolution_from_dimensions`
- **V2** `QualityParser.AnimeBlurayRegex` (`src/NzbDrone.Core/Parser/QualityParser.cs:61`): the data the starting point holds. **Answer:** not needed: Anime regex internals of QualityParser; the ticket only needs the shared parser's result.
- **V3** `QualityParser.AnimeWebDlRegex` (`src/NzbDrone.Core/Parser/QualityParser.cs:62`): the data the starting point holds. **Answer:** not needed: Anime regex internals of QualityParser; not changed by this ticket.
- **V4** `QualityParser.CodecRegex` (`src/NzbDrone.Core/Parser/QualityParser.cs:56`): the data the starting point holds. **Answer:** not needed: Codec regex internals; not changed by this ticket.
- **V5** `QualityParser.HighDefPdtvRegex` (`src/NzbDrone.Core/Parser/QualityParser.cs:64`): the data the starting point holds. **Answer:** not needed: HDTV regex internals; not changed by this ticket.
- **V6** `QualityParser.Logger` (`src/NzbDrone.Core/Parser/QualityParser.cs:15`): the data the starting point holds. **Answer:** not needed: Logger field only.
- **V7** `QualityParser.MPEG2Regex` (`src/NzbDrone.Core/Parser/QualityParser.cs:35`): the data the starting point holds. **Answer:** not needed: MPEG2 regex internals; not changed.
- **V8** `QualityParser.RawHDRegex` (`src/NzbDrone.Core/Parser/QualityParser.cs:32`): the data the starting point holds. **Answer:** not needed: RawHD regex internals; not changed.
- **V9** `QualityParser.RemuxRegex` (`src/NzbDrone.Core/Parser/QualityParser.cs:66`): the data the starting point holds. **Answer:** not needed: Remux regex internals; not changed.
- **V10** `QualityParser.SourceRegex` (`src/NzbDrone.Core/Parser/QualityParser.cs:17`): the data the starting point holds. **Answer:** not needed: Existing parser regex reused as-is by the feature; not changed, and not reached by the tests on today's code, which fail before calling the parser.
- **V11** `Quality.Bluray1080p` (`src/NzbDrone.Core/Qualities/Quality.cs:84`): the data the starting point holds. **Answer:** not needed: Quality definition constant; the feature only yields a source.
- **V12** `Quality.Bluray1080pRemux` (`src/NzbDrone.Core/Qualities/Quality.cs:118`): the data the starting point holds. **Answer:** not needed: Quality definition constant; unchanged.
- **V13** `Quality.Bluray2160p` (`src/NzbDrone.Core/Qualities/Quality.cs:117`): the data the starting point holds. **Answer:** not needed: Quality definition constant; unchanged.
- **V14** `Quality.Bluray2160pRemux` (`src/NzbDrone.Core/Qualities/Quality.cs:119`): the data the starting point holds. **Answer:** not needed: Quality definition constant; unchanged.
- **V15** `Quality.Bluray480p` (`src/NzbDrone.Core/Qualities/Quality.cs:95`): the data the starting point holds. **Answer:** not needed: Quality definition constant; unchanged.
- **V16** `MediaFileService.Add` (`src/NzbDrone.Core/MediaFiles/MediaFileService.cs:42`): `ImportApprovedEpisodes.Import` calls it with the value (through `IMediaFileService.Add`); leaves the app here: saves to the table `EpisodeFiles`. **Answer:** not needed: Persists the episode file; the title is JSON-ignored and not stored.
- **V17** `MediaFileService.Delete` (`src/NzbDrone.Core/MediaFiles/MediaFileService.cs:59`): `ImportApprovedEpisodes.Import` calls it with the value (through `IMediaFileService.Delete`); leaves the app here: saves to the table `EpisodeFiles`. **Answer:** not needed: Deletes the episode file; unrelated to the title tag.
- **V18** `DownloadHistoryService.Handle` (`src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:125`): handles the event `ImportApprovedEpisodes.Import` publishes; leaves the app here: saves to the table `DownloadHistory`. **Answer:** not needed: Download history handler; unrelated to source detection.
- **V19** `HistoryService.Handle` (`src/NzbDrone.Core/History/HistoryService.cs:188`): handles the event `ImportApprovedEpisodes.Import` publishes; leaves the app here: saves to the table `History`. **Answer:** not needed: History handler; unrelated to source detection.
- **V20** `SeriesService.GetSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:57`): `ManualImportService.GetMediaFiles` calls it with the value (through `ISeriesService.GetSeries`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Series lookup; unrelated.
- **V21** `EpisodeService.GetEpisodes` (`src/NzbDrone.Core/Tv/EpisodeService.cs:63`): `ManualImportService.ReprocessItem` calls it with the value (through `IEpisodeService.GetEpisodes`); leaves the app here: reads the table `Episodes` (the value may be in the query). **Answer:** not needed: Episode lookup; unrelated.
- **V22** `DiscordProxy.SendPayload` (`src/NzbDrone.Core/Notifications/Discord/DiscordProxy.cs:25`): `Discord.OnDownload` calls it with the value (through `IDiscordProxy.SendPayload`); leaves the app here: ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Notifications/Discord/DiscordProxy.cs:37`). **Answer:** not needed: Discord notification sending; unrelated.
- **V23** `MediaFileRepository.GetFilesWithRelativePath` (`src/NzbDrone.Core/MediaFiles/MediaFileRepository.cs:39`): `MediaFileService.GetFilesWithRelativePath` calls it with the value (through `IMediaFileRepository.GetFilesWithRelativePath`); leaves the app here: reads the table `EpisodeFiles` (the value may be in the query). **Answer:** not needed: File path query; unrelated.
- **V24** `QualityProfileService.Add` (`src/NzbDrone.Core/Profiles/Qualities/QualityProfileService.cs:50`): `QualityProfileService.AddDefaultProfile` calls it with the value; leaves the app here: saves to the table `QualityProfiles`. **Answer:** not needed: Quality profile add; unrelated.
- **V25** `DownloadHistoryRepository.FindByDownloadId` (`src/NzbDrone.Core/Download/History/DownloadHistoryRepository.cs:21`): `DownloadHistoryService.GetLatestGrab` calls it with the value (through `IDownloadHistoryRepository.FindByDownloadId`); leaves the app here: reads the table `DownloadHistory` (the value may be in the query). **Answer:** not needed: Download history query; unrelated.

## 1. unit: `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoTitleFixture.should_detect_web_source_from_title_tag_and_keep_resolution_from_dimensions`

- **Shows:** "Can Sonarr use the same logic it would use to detect source quality from a filename or title, but also search the metadata?"
- **Where:** `src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoTitleFixture.cs` line 38: `result.Source.Should().Be(QualitySource.Web);`
- **Why this level:** One class (AugmentQualityFromMediaInfo) decides the source from the title tag, so a unit test shows it.
- **Fails today with:** "Expected result.Source to be Web, but found Unknown."

## 2. unit: `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoTitleFixture.should_detect_bluray_source_from_title_tag_with_surrounding_whitespace`

- **Shows:** "Can Sonarr use the same logic it would use to detect source quality from a filename or title, but also search the metadata?"
- **Where:** `src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoTitleFixture.cs` line 49: `result.Source.Should().Be(QualitySource.Bluray);`
- **Why this level:** Same rule on a different source and a padded title, decided by the same class.
- **Fails today with:** "Expected result.Source to be Bluray, but found Unknown."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoTitleFixture.cs b/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoTitleFixture.cs
new file mode 100644
index 0000000..bdeb07c
--- /dev/null
+++ b/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoTitleFixture.cs
@@ -0,0 +1,54 @@
+using FizzWare.NBuilder;
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality;
+using NzbDrone.Core.MediaFiles.MediaInfo;
+using NzbDrone.Core.Parser.Model;
+using NzbDrone.Core.Qualities;
+using NzbDrone.Core.Test.Framework;
+
+namespace NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality
+{
+    [TestFixture]
+    public class AugmentQualityFromMediaInfoTitleFixture : CoreTest<AugmentQualityFromMediaInfo>
+    {
+        private AugmentQualityResult Augment(string title)
+        {
+            var mediaInfo = Builder<MediaInfoModel>.CreateNew()
+                                                   .With(m => m.Width = 1280)
+                                                   .With(m => m.Height = 720)
+                                                   .Build();
+
+            // The title tag is supplied through MediaInfoModel.Title
+            typeof(MediaInfoModel).GetProperty("Title")?.SetValue(mediaInfo, title);
+
+            var localEpisode = Builder<LocalEpisode>.CreateNew()
+                                                    .With(l => l.MediaInfo = mediaInfo)
+                                                    .Build();
+
+            return Subject.AugmentQuality(localEpisode, null);
+        }
+
+        [Test]
+        public void should_detect_web_source_from_title_tag_and_keep_resolution_from_dimensions()
+        {
+            var result = Augment("Nathan for You S03E08 The Hero 720p WEB-DL DD+2 0");
+
+            result.Should().NotBeNull();
+            result.Source.Should().Be(QualitySource.Web);
+            result.SourceConfidence.Should().Be(Confidence.MediaInfo);
+            result.Resolution.Should().Be(720);
+        }
+
+        [Test]
+        public void should_detect_bluray_source_from_title_tag_with_surrounding_whitespace()
+        {
+            var result = Augment("  Show S01E01 Pilot 720p BluRay x264  ");
+
+            result.Should().NotBeNull();
+            result.Source.Should().Be(QualitySource.Bluray);
+            result.SourceConfidence.Should().Be(Confidence.MediaInfo);
+            result.Resolution.Should().Be(720);
+        }
+    }
+}
````
