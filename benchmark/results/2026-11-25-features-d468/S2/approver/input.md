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

# The acceptance tests

# Acceptance tests for FEAT-2 (written)

No browser level here for this code.

## Where the value goes (D458)

The places the graph says the value may reach (🟡: it records calls, not which argument carries what), each answered by the test writer. Check that the places this feature must change have a test.

- **V1** `LocalEpisode.MediaInfo` (`src/NzbDrone.Core/Parser/Model/LocalEpisode.cs:28`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoFixture.should_return_source_from_media_info_title`
- **V2** `MediaInfoModel.ContainerFormat` (`src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoModel.cs:14`): the data the starting point holds. **Answer:** not needed: ContainerFormat is the container name, not the title tag; the new Title property carries the metadata.
- **V3** `AggregateQuality._augmentQualities` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/AggregateQuality.cs:13`): the data the starting point holds. **Answer:** test 2 `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.AggregateQualityFixture.should_return_webdl_when_file_name_has_hdtv_but_media_info_title_indicates_webdl`
- **V4** `AggregateQuality._logger` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/AggregateQuality.cs:14`): the data the starting point holds. **Answer:** not needed: Logger only, no effect on quality.
- **V5** `AugmentQualityResult.Resolution` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityResult.cs:10`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoFixture.should_return_source_from_media_info_title`
- **V6** `AugmentQualityResult.ResolutionConfidence` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityResult.cs:11`): the data the starting point holds. **Answer:** not needed: Resolution confidence stays MediaInfo as today; only the source changes.
- **V7** `AugmentQualityResult.Revision` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityResult.cs:12`): the data the starting point holds. **Answer:** not needed: Revision is not affected by the source detection.
- **V8** `AugmentQualityResult.RevisionConfidence` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityResult.cs:13`): the data the starting point holds. **Answer:** not needed: Revision confidence is not affected.
- **V9** `AugmentQualityResult.Source` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityResult.cs:8`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoFixture.should_return_source_from_media_info_title`
- **V10** `AugmentQualityResult.SourceConfidence` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityResult.cs:9`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoFixture.should_return_source_from_media_info_title`
- **V11** `IAugmentQuality.Name` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/IAugmentQuality.cs:9`): the data the starting point holds. **Answer:** not needed: The augmenter name is only used in log output.
- **V12** `LocalEpisode.Quality` (`src/NzbDrone.Core/Parser/Model/LocalEpisode.cs:26`): the data the starting point holds. **Answer:** test 2 `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.AggregateQualityFixture.should_return_webdl_when_file_name_has_hdtv_but_media_info_title_indicates_webdl`
- **V13** `QualityModel.ResolutionDetectionSource` (`src/NzbDrone.Core/Qualities/QualityModel.cs:16`): the data the starting point holds. **Answer:** not needed: Resolution still comes from the video size, as today.
- **V14** `QualityModel.RevisionDetectionSource` (`src/NzbDrone.Core/Qualities/QualityModel.cs:19`): the data the starting point holds. **Answer:** not needed: Revision detection is not changed.
- **V15** `QualityModel.SourceDetectionSource` (`src/NzbDrone.Core/Qualities/QualityModel.cs:13`): the data the starting point holds. **Answer:** test 2 `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.AggregateQualityFixture.should_return_webdl_when_file_name_has_hdtv_but_media_info_title_indicates_webdl`
- **V16** `HistoryService.Handle` (`src/NzbDrone.Core/History/HistoryService.cs:188`): reads `LocalEpisode.Quality`; leaves the app here: saves to the table `History`. **Answer:** not needed: Only stores the already-decided quality in history.
- **V17** `MediaFileService.Add` (`src/NzbDrone.Core/MediaFiles/MediaFileService.cs:42`): `ImportApprovedEpisodes.Import` calls it with the value (through `IMediaFileService.Add`); leaves the app here: saves to the table `EpisodeFiles`. **Answer:** not needed: Only saves the already-decided quality.
- **V18** `MediaFileService.Delete` (`src/NzbDrone.Core/MediaFiles/MediaFileService.cs:59`): `ImportApprovedEpisodes.Import` calls it with the value (through `IMediaFileService.Delete`); leaves the app here: saves to the table `EpisodeFiles`. **Answer:** not needed: Deletes a file record; unrelated to detection.
- **V19** `DownloadHistoryService.Handle` (`src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:125`): handles the event `ImportApprovedEpisodes.Import` publishes; leaves the app here: saves to the table `DownloadHistory`. **Answer:** not needed: Only stores the already-decided quality.
- **V20** `EpisodeService.GetEpisodes` (`src/NzbDrone.Core/Tv/EpisodeService.cs:63`): `ManualImportService.Execute` calls it with the value (through `IEpisodeService.GetEpisodes`); leaves the app here: reads the table `Episodes` (the value may be in the query). **Answer:** not needed: Episode lookup; unrelated to detection.
- **V21** `SeriesService.GetSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:57`): `ManualImportService.Execute` calls it with the value (through `ISeriesService.GetSeries`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Series lookup; unrelated to detection.
- **V22** `DownloadHistoryService.Handle` (`src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:166`): handles the event `ManualImportService.Execute` publishes; leaves the app here: saves to the table `DownloadHistory`. **Answer:** not needed: Only stores the already-decided quality.
- **V23** `MediaFileRepository.GetFilesWithRelativePath` (`src/NzbDrone.Core/MediaFiles/MediaFileRepository.cs:39`): `MediaFileService.GetFilesWithRelativePath` calls it with the value (through `IMediaFileRepository.GetFilesWithRelativePath`); leaves the app here: reads the table `EpisodeFiles` (the value may be in the query). **Answer:** not needed: File path lookup; unrelated to detection.
- **V24** `DiscordProxy.SendPayload` (`src/NzbDrone.Core/Notifications/Discord/DiscordProxy.cs:25`): `Discord.OnDownload` calls it with the value (through `IDiscordProxy.SendPayload`); leaves the app here: ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Notifications/Discord/DiscordProxy.cs:37`). **Answer:** not needed: Notification payload built from the decided quality.
- **V25** `SeriesRepository.FindByTitle` (`src/NzbDrone.Core/Tv/SeriesRepository.cs:35`): `SeriesService.FindByTitle` calls it with the value (through `ISeriesRepository.FindByTitle`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Series title lookup; unrelated to detection.

## 1. unit: `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoFixture.should_return_source_from_media_info_title`

- **Shows:** "Can Sonarr use the same logic it would use to detect source quality from a filename or title, but also search the metadata?"
- **Where:** `src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoFixture.cs` line 95: `result.Source.Should().Be(expectedSource);`
- **Why this level:** One augmenter decides the source from the metadata title; cases cover WEB-DL and BluRay.
- **Fails today with:** "Expected result.Source to be Web, but found Unknown."
- **The only test of this criterion, because:** The one test is parameterised with TestCase rows for a WEB-DL title and a BluRay title, so the neighbouring input is already covered.

## 2. unit: `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.AggregateQualityFixture.should_return_webdl_when_file_name_has_hdtv_but_media_info_title_indicates_webdl`

- **Shows:** "from the metadata it could detect that it is WEB-DL"
- **Where:** `src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/AggregateQualityFixture.cs` line 204: `result.Quality.Quality.Should().Be(resolution == 720 ? Quality.WEBDL720p : Quality.WEBDL1080p);`
- **Why this level:** AggregateQuality with the real file name and media info augmenters decides the final quality, no endpoint needed.
- **Fails today with:** "Expected result.Quality.Quality to be WEBDL-1080p, but found HDTV-1080p."
- **The only test of this criterion, because:** The ticket's single example (HDTV file name, WEB-DL in metadata) is the whole criterion; the test runs it at 720p and 1080p.


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/AggregateQualityFixture.cs b/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/AggregateQualityFixture.cs
index b88b66f..3cb2b41 100644
--- a/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/AggregateQualityFixture.cs
+++ b/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/AggregateQualityFixture.cs
@@ -170,5 +170,38 @@ public void should_return_version_2_when_file_name_indicates_v0_and_release_name
             result.Quality.Revision.Version.Should().Be(2);
             result.Quality.RevisionDetectionSource.Should().Be(QualityDetectionSource.Name);
         }
+
+        [TestCase("Nathan for You S03E08 The Hero 720p WEB-DL DD+2 0", 1280, 720, 720, 0)]
+        [TestCase("Nathan for You S03E08 The Hero 1080p WEB-DL DD+2 0", 1920, 1080, 1080, 1)]
+        public void should_return_webdl_when_file_name_has_hdtv_but_media_info_title_indicates_webdl(string title, int width, int height, int resolution, int unused)
+        {
+            var mediaInfo = new NzbDrone.Core.MediaFiles.MediaInfo.MediaInfoModel { Width = width, Height = height };
+            typeof(NzbDrone.Core.MediaFiles.MediaInfo.MediaInfoModel).GetProperty("Title")?.SetValue(mediaInfo, title);
+
+            var hdtv = resolution == 720 ? Quality.HDTV720p : Quality.HDTV1080p;
+
+            var localEpisode = new LocalEpisode
+            {
+                MediaInfo = mediaInfo,
+                FileEpisodeInfo = new ParsedEpisodeInfo
+                {
+                    Quality = new QualityModel(hdtv)
+                    {
+                        SourceDetectionSource = QualityDetectionSource.Name,
+                        ResolutionDetectionSource = QualityDetectionSource.Name
+                    }
+                }
+            };
+
+            Mocker.SetConstant<IEnumerable<IAugmentQuality>>(new IAugmentQuality[]
+            {
+                new AugmentQualityFromFileName(),
+                Mocker.Resolve<AugmentQualityFromMediaInfo>()
+            });
+
+            var result = Subject.Aggregate(localEpisode, null);
+
+            result.Quality.Quality.Should().Be(resolution == 720 ? Quality.WEBDL720p : Quality.WEBDL1080p);
+        }
     }
 }
diff --git a/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoFixture.cs b/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoFixture.cs
index 367a4cf..e0df538 100644
--- a/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoFixture.cs
+++ b/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoFixture.cs
@@ -4,6 +4,7 @@
 using NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality;
 using NzbDrone.Core.MediaFiles.MediaInfo;
 using NzbDrone.Core.Parser.Model;
+using NzbDrone.Core.Qualities;
 using NzbDrone.Core.Test.Framework;
 
 namespace NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality
@@ -66,5 +67,34 @@ public void should_return_closest_resolution(int mediaInfoWidth, int mediaInfoHe
             result.Should().NotBe(null);
             result.Resolution.Should().Be(expectedResolution);
         }
+
+        private static void SetTitle(MediaInfoModel mediaInfo, string title)
+        {
+            // Title is the container's 'Movie name' tag; set by reflection so this compiles before the property exists.
+            typeof(MediaInfoModel).GetProperty("Title")?.SetValue(mediaInfo, title);
+        }
+
+        [TestCase("Nathan for You S03E08 The Hero 720p WEB-DL DD+2 0", 1280, 720, QualitySource.Web, 720)]
+        [TestCase("Show S01E01 1080p BluRay x264", 1920, 1080, QualitySource.Bluray, 1080)]
+        public void should_return_source_from_media_info_title(string title, int width, int height, QualitySource expectedSource, int expectedResolution)
+        {
+            var mediaInfo = Builder<MediaInfoModel>.CreateNew()
+                                                   .With(m => m.Width = width)
+                                                   .With(m => m.Height = height)
+                                                   .Build();
+
+            SetTitle(mediaInfo, title);
+
+            var localEpisode = Builder<LocalEpisode>.CreateNew()
+                                                    .With(l => l.MediaInfo = mediaInfo)
+                                                    .Build();
+
+            var result = Subject.AugmentQuality(localEpisode, null);
+
+            result.Should().NotBe(null);
+            result.Source.Should().Be(expectedSource);
+            result.SourceConfidence.Should().Be(Confidence.MediaInfo);
+            result.Resolution.Should().Be(expectedResolution);
+        }
     }
 }
````
