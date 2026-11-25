You stand in for the developer who approves a feature's acceptance tests before anything is built (D426). A test writer
wrote them from the ticket below; code has already checked that each one fails today on its own assertion, for the
reason it names. What code can't tell, and what you judge, is whether these tests capture what the ticket asks for.

For each test, answer **keep** or **change**:

- **keep** when the test checks behaviour the ticket asks for, in a way that would pass once the feature is built as
  the ticket describes it.
- **change** when it checks something the ticket doesn't ask for, asks for less or more than the ticket, or pins a
  detail the ticket leaves open (an exact message, a name or format nobody asked for). Say plainly what should change,
  in one or two sentences a test writer can act on.

Under `missing`, list anything the ticket clearly asks for that no test shows (leave it empty when nothing is missing).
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

## 1. unit: `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoSourceFixture.should_detect_web_dl_source_from_metadata_title`

- **Shows:** "Can Sonarr use the same logic it would use to detect source quality from a filename or title, but also search the metadata?"
- **Where:** `src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoSourceFixture.cs` line 38: `result.Source.Should().Be(QualitySource.Web);`
- **Why this level:** One augmenter class decides the source from the file's metadata, so a unit test shows it.
- **Fails today with:** "Expected result.Source to be Web, but found Unknown."

## 2. unit: `NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality.AugmentQualityFromMediaInfoSourceFixture.should_detect_bluray_source_from_metadata_title`

- **Shows:** "Can Sonarr use the same logic it would use to detect source quality from a filename or title, but also search the metadata?"
- **Where:** `src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoSourceFixture.cs` line 47: `result.Source.Should().Be(QualitySource.Bluray);`
- **Why this level:** The same rule on a neighbouring input (BluRay instead of WEB-DL), decided by the same class.
- **Fails today with:** "Expected result.Source to be Bluray, but found Unknown."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoSourceFixture.cs b/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoSourceFixture.cs
new file mode 100644
index 0000000..5736116
--- /dev/null
+++ b/src/NzbDrone.Core.Test/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfoSourceFixture.cs
@@ -0,0 +1,50 @@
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
+    public class AugmentQualityFromMediaInfoSourceFixture : CoreTest<AugmentQualityFromMediaInfo>
+    {
+        private AugmentQualityResult Augment(string title, int width, int height)
+        {
+            var raw = "{\"format\":{\"format_name\":\"matroska,webm\",\"tags\":{\"title\":\"" + title + "\"}}}";
+
+            var mediaInfo = Builder<MediaInfoModel>.CreateNew()
+                                                   .With(m => m.Width = width)
+                                                   .With(m => m.Height = height)
+                                                   .With(m => m.RawStreamData = raw)
+                                                   .Build();
+
+            var localEpisode = Builder<LocalEpisode>.CreateNew()
+                                                    .With(l => l.MediaInfo = mediaInfo)
+                                                    .Build();
+
+            return Subject.AugmentQuality(localEpisode, null);
+        }
+
+        [Test]
+        public void should_detect_web_dl_source_from_metadata_title()
+        {
+            var result = Augment("Nathan for You S03E08 The Hero 720p WEB-DL DD+2 0", 1280, 720);
+
+            result.Should().NotBeNull();
+            result.Source.Should().Be(QualitySource.Web);
+        }
+
+        [Test]
+        public void should_detect_bluray_source_from_metadata_title()
+        {
+            var result = Augment("Nathan for You S03E08 The Hero 1080p BluRay x264", 1920, 1080);
+
+            result.Should().NotBeNull();
+            result.Source.Should().Be(QualitySource.Bluray);
+        }
+    }
+}
````
