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

- **V1** `LocalEpisode.MediaInfo` (`src/NzbDrone.Core/Parser/Model/LocalEpisode.cs:28`): the data the starting point holds. **Answer:** test 2 `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoTitleFixture.should_detect_webdl_source_from_media_info_title`
- **V2** `MediaInfoModel.ContainerFormat` (`src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoModel.cs:14`): the data the starting point holds. **Answer:** not needed: ContainerFormat is not where the title tag lives; the title is read from RawStreamData.
- **V3** `AggregationService.Augment` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/AggregationService.cs:42`): reads `LocalEpisode.MediaInfo`. **Answer:** not needed: AggregationService only calls the augmenters; it does not change how the title is read.
- **V4** `AugmentLanguageFromMediaInfo.AugmentLanguage` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Language/AugmentLanguageFromMediaInfo.cs:15`): reads `LocalEpisode.MediaInfo`. **Answer:** not needed: The language augmenter doesn't use quality or the title tag.
- **V5** `AugmentQualityFromMediaInfo.AugmentQuality` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfo.cs:19`): reads `LocalEpisode.MediaInfo`. **Answer:** test 2 `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoTitleFixture.should_detect_webdl_source_from_media_info_title`
- **V6** `ImportApprovedEpisodes.Import` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/ImportApprovedEpisodes.cs:47`): reads `LocalEpisode.MediaInfo`. **Answer:** not needed: Import only saves the already-aggregated quality.
- **V7** `MediaInfoFormatter.FormatAudioCodec` (`src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoFormatter.cs:32`): reads `MediaInfoModel.ContainerFormat`. **Answer:** not needed: Formats the audio codec for display; unrelated to the source.
- **V8** `MediaInfoFormatter.FormatVideoCodec` (`src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoFormatter.cs:164`): reads `MediaInfoModel.ContainerFormat`. **Answer:** not needed: Formats the video codec for display; unrelated to the source.
- **V9** `VideoFileInfoReader.GetMediaInfo` (`src/NzbDrone.Core/MediaFiles/MediaInfo/VideoFileInfoReader.cs:51`): reads `MediaInfoModel.ContainerFormat`. **Answer:** not needed: Reading the file already stores RawStreamData, which has the title tag.
- **V10** `DiskProviderBase.GetFileSize` (`src/NzbDrone.Common/Disk/DiskProviderBase.cs:175`): `AggregationService.Augment` calls it with the value (through `IDiskProvider.GetFileSize`). **Answer:** not needed: Only reads the file size.
- **V11** `IAggregateLocalEpisode.Aggregate` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/IAggregateLocalEpisode.cs:8`): `AggregationService.Augment` calls it with the value (4 implementations, not followed). **Answer:** not needed: The interface is unchanged; the change is inside one implementation.
- **V12** `AugmentingFailedException.ctor` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/AggregationFailedException.cs:8`): `AggregationService.Augment` calls it with the value. **Answer:** not needed: Only an exception constructor.
- **V13** `SceneNameCalculator.GetSceneName` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/SceneNameCalculator.cs:10`): `AggregationService.Augment` calls it with the value. **Answer:** not needed: Scene name calculation doesn't use the metadata title.
- **V14** `EnumerableExtensions.AddIfNotNull` (`src/NzbDrone.Common/Extensions/IEnumerableExtensions.cs:81`): `AugmentLanguageFromMediaInfo.AugmentLanguage` calls it with the value (a helper called from 56 places: not walked on). **Answer:** not needed: A generic helper, not involved in quality.
- **V15** `AugmentLanguageResult.ctor` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Language/AugmentLanguageResult.cs:11`): `AugmentLanguageFromMediaInfo.AugmentLanguage` calls it with the value. **Answer:** not needed: Language result constructor; unrelated to quality.
- **V16** `MediaFileService.Add` (`src/NzbDrone.Core/MediaFiles/MediaFileService.cs:42`): `ImportApprovedEpisodes.Import` calls it with the value (through `IMediaFileService.Add`); leaves the app here: saves to the table `EpisodeFiles`. **Answer:** not needed: Persists whatever quality was computed; the change is in the computation.
- **V17** `MediaFileService.Delete` (`src/NzbDrone.Core/MediaFiles/MediaFileService.cs:59`): `ImportApprovedEpisodes.Import` calls it with the value (through `IMediaFileService.Delete`); leaves the app here: saves to the table `EpisodeFiles`. **Answer:** not needed: Deletes files; unrelated to the title tag.
- **V18** `DownloadHistoryService.Handle` (`src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:125`): handles the event `ImportApprovedEpisodes.Import` publishes; leaves the app here: saves to the table `DownloadHistory`. **Answer:** not needed: Records history of the already-computed quality.
- **V19** `HistoryService.Handle` (`src/NzbDrone.Core/History/HistoryService.cs:188`): handles the event `ImportApprovedEpisodes.Import` publishes; leaves the app here: saves to the table `History`. **Answer:** not needed: Records history of the already-computed quality.
- **V20** `MediaFileRepository.GetFilesWithRelativePath` (`src/NzbDrone.Core/MediaFiles/MediaFileRepository.cs:39`): `MediaFileService.GetFilesWithRelativePath` calls it with the value (through `IMediaFileRepository.GetFilesWithRelativePath`); leaves the app here: reads the table `EpisodeFiles` (the value may be in the query). **Answer:** not needed: A repository read, unrelated to the title tag.
- **V21** `DiscordProxy.SendPayload` (`src/NzbDrone.Core/Notifications/Discord/DiscordProxy.cs:25`): `Discord.OnDownload` calls it with the value (through `IDiscordProxy.SendPayload`); leaves the app here: ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Notifications/Discord/DiscordProxy.cs:37`). **Answer:** not needed: Notification sending; consumes the final quality only.
- **V22** `NotifiarrProxy.ProcessNotification` (`src/NzbDrone.Core/Notifications/Notifiarr/NotifiarrProxy.cs:64`): `NotifiarrProxy.SendNotification` calls it with the value; leaves the app here: ❓ outside HTTP POST through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Notifications/Notifiarr/NotifiarrProxy.cs:80`). **Answer:** not needed: Notification sending; consumes the final quality only.
- **V23** `SignalRMessageBroadcaster.BroadcastMessage` (`src/NzbDrone.SignalR/MessageHub.cs:18`): `RestControllerWithSignalR.BroadcastResourceChange` calls it with the value (through `IBroadcastSignalRMessage.BroadcastMessage`); leaves the app here: sends the message `receiveMessage`. **Answer:** not needed: Broadcasts the resource unchanged.

## 1. unit: `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoTitleFixture.should_detect_television_source_from_media_info_title`

- **Shows:** "Can Sonarr use the same logic it would use to detect source quality from a filename or title, but also search the metadata?"
- **Where:** `src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoTitleFixture.cs` line 53: `result.Source.Should().Be(QualitySource.Television);`
- **Why this level:** One augmenter class decides the source from the title tag, so a unit test shows it.
- **Fails today with:** "Expected result.Source to be Television, but found Unknown."
- **The only test of this criterion, because:** This is the general 'search the metadata with the title logic' request; the WEB-DL tests cover the ticket's example and its spelling variation.

## 2. unit: `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoTitleFixture.should_detect_webdl_source_from_media_info_title`

- **Shows:** "from the metadata it could detect that it is WEB-DL"
- **Where:** `src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoTitleFixture.cs` line 34: `result.Source.Should().Be(QualitySource.Web);`
- **Why this level:** One augmenter class decides the source from the title tag, so a unit test shows it.
- **Fails today with:** "Expected result.Source to be Web, but found Unknown."

## 3. unit: `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoTitleFixture.should_detect_webdl_source_from_media_info_title_without_hyphen`

- **Shows:** "from the metadata it could detect that it is WEB-DL"
- **Where:** `src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoTitleFixture.cs` line 44: `result.Source.Should().Be(QualitySource.Web);`
- **Why this level:** Same rule on the neighbouring spelling WEBDL, still one class's decision.
- **Fails today with:** "Expected result.Source to be Web, but found Unknown."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoTitleFixture.cs b/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoTitleFixture.cs
new file mode 100644
index 0000000..6faae28
--- /dev/null
+++ b/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoTitleFixture.cs
@@ -0,0 +1,56 @@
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
+        private LocalEpisode GivenTitle(string title)
+        {
+            var mediaInfo = Builder<MediaInfoModel>.CreateNew()
+                                                   .With(m => m.Width = 1280)
+                                                   .With(m => m.Height = 720)
+                                                   .With(m => m.RawStreamData = "{\"streams\":[],\"format\":{\"tags\":{\"title\":\"" + title + "\"}}}")
+                                                   .Build();
+
+            return Builder<LocalEpisode>.CreateNew()
+                                        .With(l => l.MediaInfo = mediaInfo)
+                                        .Build();
+        }
+
+        [Test]
+        public void should_detect_webdl_source_from_media_info_title()
+        {
+            var result = Subject.AugmentQuality(GivenTitle("Nathan for You S03E08 The Hero 720p WEB-DL DD+2 0"), null);
+
+            result.Should().NotBeNull();
+            result.Source.Should().Be(QualitySource.Web);
+            result.Resolution.Should().Be(720);
+        }
+
+        [Test]
+        public void should_detect_webdl_source_from_media_info_title_without_hyphen()
+        {
+            var result = Subject.AugmentQuality(GivenTitle("Nathan for You S03E08 The Hero 720p WEBDL"), null);
+
+            result.Should().NotBeNull();
+            result.Source.Should().Be(QualitySource.Web);
+        }
+
+        [Test]
+        public void should_detect_television_source_from_media_info_title()
+        {
+            var result = Subject.AugmentQuality(GivenTitle("Nathan for You S03E08 The Hero 720p HDTV x264"), null);
+
+            result.Should().NotBeNull();
+            result.Source.Should().Be(QualitySource.Television);
+        }
+    }
+}
````
