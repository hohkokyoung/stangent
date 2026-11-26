You stand in for the developer who approves a feature's acceptance tests before anything is built (D426). A test writer
wrote them from the ticket below; code has already checked that each one fails today on its own assertion, for the
reason it names. What code can't tell, and what you judge, is whether these tests capture what the ticket asks for.

For each test, answer **keep** or **change**:

- **keep** when the test checks behaviour the ticket asks for, in a way that would pass once the feature is built as
  the ticket describes it.
- **change** when it checks something the ticket doesn't ask for, asks for less or more than the ticket, or pins a
  detail the ticket leaves open (an exact message or format a user would read that nobody asked for). Say plainly what
  should change, in one or two sentences a test writer can act on, **in the `change` field** (`why` says why).
  A new type's or method's name is the test writer's choice (D479): don't ask to change a name only.

Under `missing`, list anything the ticket clearly asks for that no test shows (leave it empty when nothing is missing).
The list may hold **guards** (D477): tests of what must keep working, which pass today. Answer them by number as you
answer the tests. Something that must keep working with no guard goes under `missing`: the writer adds it as a guard.

**Where the value goes (D458).** The tests come with a list of the places the code graph says the ticket's value
reaches, and the test writer's answer for each: the test that shows it, or why it's "not needed". Read the "not needed"
answers. A place the feature must also change for the ticket to work, waved off as not needed, is missing: list it under
`missing`, saying what should be shown there (example: the ticket says prices keep two decimals; a test shows the cart
total keeps them, but the place that writes the total onto the invoice is "not needed": list "a test that the invoice
total keeps two decimals"). A place that truly doesn't touch what the ticket asks for stays as it is.
Judge from the ticket and the tests only: you have no tools, and nothing else is shown to you. Don't ask questions;
answer every test by its number, once. Return your answer as your structured output.

# The ticket: FEAT-5

## Summary

````text
Problem  identifying Series title
````

## Description

````text
### Is there an existing issue for this?

- [X] I have searched the existing open and closed issues

### Current Behavior


When the RSS processes the series, is getting the year as the Title. This causes not matching the series.The problem is in "ParsingService|No matching series Star Wars Tripulación Perdida (2024/" in the next part of log

2025-01-08 16:50:37.1|Debug|DownloadDecisionMaker|Processing release 'Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p/ESP/EAC3 5.1/ING/EAC3 5.1 Atmos/SUBS) SPWEB' from 'Torrent RSS Feed'
2025-01-08 16:50:37.1|Debug|Parser|Parsing string 'Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p/ESP/EAC3 5.1/ING/EAC3 5.1 Atmos/SUBS) SPWEB'
2025-01-08 16:50:37.1|Debug|Parser|Episode Parsed. Star Wars Tripulación Perdida (2024/ - S01E07 
2025-01-08 16:50:37.1|Debug|Parser|Languages parsed: Spanish, English
2025-01-08 16:50:37.1|Debug|QualityParser|Trying to parse quality for 'Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p/ESP/EAC3 5.1/ING/EAC3 5.1 Atmos/SUBS) SPWEB'
2025-01-08 16:50:37.1|Debug|Parser|Quality parsed: WEBDL-1080p v1
2025-01-08 16:50:37.1|Debug|Parser|Release Group parsed: 
2025-01-08 16:50:37.1|Debug|ParsingService|No matching series Star Wars Tripulación Perdida (2024/
2025-01-08 16:50:37.1|Debug|DownloadDecisionMaker|Release 'Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p/ESP/EAC3 5.1/ING/EAC3 5.1 Atmos/SUBS) SPWEB' from 'Torrent RSS Feed' rejected for the following reasons: [Permanent] Unknown Series

### Expected Behavior

Just identify the Series without the year:
2025-01-08 16:50:37.1|Debug|ParsingService|Matching series Star Wars Tripulación Perdida


### Steps To Reproduce

in version 4.0.12.2823, put debug mode and try to get episodes from a RSS feed that cointains the year inside ( and separated by /

Like  'Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p/ESP/EAC3 5.1/ING/EAC3 5.1 Atmos/SUBS) SPWEB'

### Environment

```markdown
Versión 4.0.12.2823
Versión del paquete 4.0.12.2823-ls265 por linuxserver.io
.NET Yes (6.0.13)
Docker Yes
Base de datos Sqlite 3.47.1
Migración de la base de datos 215
Directorio AppData /config
Directorio de Arranque /app/sonarr/bin
Modo Console
Os Ubuntu 24
```


### What branch are you running?

Main

### Trace Logs?

2025-01-08 16:50:37.1|Debug|DownloadDecisionMaker|Processing release 'Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p/ESP/EAC3 5.1/ING/EAC3 5.1 Atmos/SUBS) SPWEB' from 'Torrent RSS Feed'
2025-01-08 16:50:37.1|Debug|Parser|Parsing string 'Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p/ESP/EAC3 5.1/ING/EAC3 5.1 Atmos/SUBS) SPWEB'
2025-01-08 16:50:37.1|Debug|Parser|Episode Parsed. Star Wars Tripulación Perdida (2024/ - S01E07 
2025-01-08 16:50:37.1|Debug|Parser|Languages parsed: Spanish, English
2025-01-08 16:50:37.1|Debug|QualityParser|Trying to parse quality for 'Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p/ESP/EAC3 5.1/ING/EAC3 5.1 Atmos/SUBS) SPWEB'
2025-01-08 16:50:37.1|Debug|Parser|Quality parsed: WEBDL-1080p v1
2025-01-08 16:50:37.1|Debug|Parser|Release Group parsed: 
2025-01-08 16:50:37.1|Debug|ParsingService|No matching series Star Wars Tripulación Perdida (2024/
2025-01-08 16:50:37.1|Debug|DownloadDecisionMaker|Release 'Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p/ESP/EAC3 5.1/ING/EAC3 5.1 Atmos/SUBS) SPWEB' from 'Torrent RSS Feed' rejected for the following reasons: [Permanent] Unknown Series

### Anything else?

_No response_
````

# The acceptance tests

# Acceptance tests for FEAT-5 (written)

No browser level here for this code.

## Where the value goes (D458)

The places the graph says the value may reach (🟡: it records calls, not which argument carries what), each answered by the test writer. Check that the places this feature must change have a test.

- **V1** `Parser.Logger` (`src/NzbDrone.Core/Parser/Parser.cs:18`): the data the starting point holds. **Answer:** not needed: Only the logger field; logging the parsed result does not change what the title is.
- **V2** `Parser.ParseMatchCollection` (`src/NzbDrone.Core/Parser/Parser.cs:1017`): reads `Parser.Logger`. **Answer:** test 2 `NzbDrone.Core.Test.ParserTests.SlashSeparatedYearParserFixture.should_parse_series_title_without_year_for_other_slash_separated_releases`
- **V3** `Parser.ParsePath` (`src/NzbDrone.Core/Parser/Parser.cs:592`): reads `Parser.Logger`. **Answer:** not needed: ParsePath only wraps ParseTitle for file paths; the ticket is about RSS release titles.
- **V4** `Parser.ParseSeriesName` (`src/NzbDrone.Core/Parser/Parser.cs:823`): reads `Parser.Logger`. **Answer:** not needed: ParseSeriesName is a separate entry point for series names, not the release title parse in the ticket.
- **V5** `Parser.ParseTitle` (`src/NzbDrone.Core/Parser/Parser.cs:692`): reads `Parser.Logger`. **Answer:** test 1 `NzbDrone.Core.Test.ParserTests.SlashSeparatedYearParserFixture.should_parse_series_title_without_year_and_open_bracket_for_slash_separated_release`
- **V6** `Parser.SimplifyTitle` (`src/NzbDrone.Core/Parser/Parser.cs:663`): reads `Parser.Logger`. **Answer:** not needed: SimplifyTitle strips tokens before matching; the fix is in what the series regex captures.
- **V7** `Parser.ValidateBeforeParsing` (`src/NzbDrone.Core/Parser/Parser.cs:1259`): reads `Parser.Logger`. **Answer:** not needed: ValidateBeforeParsing only rejects junk titles; this title already passes it.
- **V8** `RegexExtensions.EndIndex` (`src/NzbDrone.Common/Extensions/RegexExtensions.cs:7`): `Parser.ParseMatchCollection` calls it with the value. **Answer:** not needed: EndIndex is a regex helper that is not affected by the title.
- **V9** `StringExtensions.IsNotNullOrWhiteSpace` (`src/NzbDrone.Common/Extensions/StringExtensions.cs:107`): `Parser.ParseMatchCollection` calls it with the value (a helper called from 236 places: not walked on). **Answer:** not needed: Generic string helper only checking for non-empty values.
- **V10** `StringExtensions.IsNullOrWhiteSpace` (`src/NzbDrone.Common/Extensions/StringExtensions.cs:102`): `Parser.ParseMatchCollection` calls it with the value (a helper called from 194 places: not walked on). **Answer:** not needed: Generic string helper only checking for empty values.
- **V11** `InvalidDateException.ctor` (`src/NzbDrone.Core/Parser/InvalidDateException.cs:7`): `Parser.ParseMatchCollection` calls it with the value. **Answer:** not needed: Only thrown for invalid dates, not relevant to this series title.
- **V12** `Parser.GetSeriesTitleInfo` (`src/NzbDrone.Core/Parser/Parser.cs:986`): `Parser.ParseMatchCollection` calls it with the value. **Answer:** not needed: Builds title info from the already-parsed title; it is covered through the parsed SeriesTitle.
- **V13** `Parser.ParseDecimal` (`src/NzbDrone.Core/Parser/Parser.cs:1339`): `Parser.ParseMatchCollection` calls it with the value. **Answer:** not needed: Decimal parsing is not related to the series title.
- **V14** `Parser.ParseNumber` (`src/NzbDrone.Core/Parser/Parser.cs:1320`): `Parser.ParseMatchCollection` calls it with the value. **Answer:** not needed: Number parsing for season and episode already works for this release.
- **V15** `ParseController.Parse` (`src/Sonarr.Api.V3/Parse/ParseController.cs:29`): calls `Parser.ParsePath`, and gets what it returns. **Answer:** not needed: The API controller only forwards the ParsePath result, so the parser tests cover the change.
- **V16** `EpisodeService.GetEpisodes` (`src/NzbDrone.Core/Tv/EpisodeService.cs:67`): `ManualImportService.Execute` calls it with the value (through `IEpisodeService.GetEpisodes`); leaves the app here: reads the table `Episodes` (the value may be in the query). **Answer:** not needed: Downstream of the parse in manual import; the title fix needs no change here.
- **V17** `SeriesService.GetSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:62`): `ManualImportService.Execute` calls it with the value (through `ISeriesService.GetSeries`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Downstream series lookup that takes the parsed result; the fix is in the parser.
- **V18** `DownloadHistoryService.Handle` (`src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:165`): handles the event `ManualImportService.Execute` publishes; leaves the app here: saves to the table `DownloadHistory`. **Answer:** not needed: Download history persistence after import, not affected by title parsing.
- **V19** `MediaFileService.Add` (`src/NzbDrone.Core/MediaFiles/MediaFileService.cs:42`): `ImportApprovedEpisodes.Import` calls it with the value (through `IMediaFileService.Add`); leaves the app here: saves to the table `EpisodeFiles`. **Answer:** not needed: Persistence of episode files, not affected.
- **V20** `MediaFileService.Delete` (`src/NzbDrone.Core/MediaFiles/MediaFileService.cs:59`): `ImportApprovedEpisodes.Import` calls it with the value (through `IMediaFileService.Delete`); leaves the app here: saves to the table `EpisodeFiles`. **Answer:** not needed: Persistence of episode files, not affected.
- **V21** `CommandQueueManager.Push` (`src/NzbDrone.Core/Messaging/Commands/CommandQueueManager.cs:101`): `ImportApprovedEpisodes.Import` calls it with the value (through `IManageCommandQueue.Push`); leaves the app here: saves to the table `Commands`. **Answer:** not needed: Command queue push, not affected.
- **V22** `DownloadHistoryService.Handle` (`src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:124`): handles the event `ImportApprovedEpisodes.Import` publishes; leaves the app here: saves to the table `DownloadHistory`. **Answer:** not needed: History persistence, not affected.
- **V23** `HistoryService.Handle` (`src/NzbDrone.Core/History/HistoryService.cs:190`): handles the event `ImportApprovedEpisodes.Import` publishes; leaves the app here: saves to the table `History`. **Answer:** not needed: History persistence, not affected.
- **V24** `SeriesRepository.FindByTitle` (`src/NzbDrone.Core/Tv/SeriesRepository.cs:36`): `SeriesService.FindByTitle` calls it with the value (through `ISeriesRepository.FindByTitle`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Looks up by the clean title; it works once the parser gives the title without the year.
- **V25** `DownloadHistoryRepository.FindByDownloadId` (`src/NzbDrone.Core/Download/History/DownloadHistoryRepository.cs:21`): `DownloadHistoryService.GetLatestGrab` calls it with the value (through `IDownloadHistoryRepository.FindByDownloadId`); leaves the app here: reads the table `DownloadHistory` (the value may be in the query). **Answer:** not needed: Looks up by download id, not by title.

## 1. unit: `NzbDrone.Core.Test.ParserTests.SlashSeparatedYearParserFixture.should_parse_series_title_without_year_and_open_bracket_for_slash_separated_release`

- **Shows:** "Just identify the Series without the year:"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/SlashSeparatedYearParserFixture.cs` line 15: `result.SeriesTitle.Should().Be(title);`
- **Why this level:** The parser alone decides the series title, so a unit test on ParseTitle shows it with the ticket's own release name.
- **Fails today with:** "Expected string to be "Star Wars Tripulación Perdida" with a length of 29, but "Star Wars Tripulación Perdida (2024/" has a length of 36, differs near " (2" (index 29)."
- **The only test of this criterion, because:** This is the ticket's exact release name; the neighbouring forms are covered by the separate test under the same criterion.

## 2. unit: `NzbDrone.Core.Test.ParserTests.SlashSeparatedYearParserFixture.should_parse_series_title_without_year_for_other_slash_separated_releases`

- **Shows:** "Just identify the Series without the year:"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/SlashSeparatedYearParserFixture.cs` line 26: `result.SeriesTitle.Should().Be(title);`
- **Why this level:** Same parser rule on other slash-separated releases (different season/episode and tags); a unit test on ParseTitle is the lowest level.
- **Fails today with:** "Expected string to be "Show Name" with a length of 9, but "Show Name (2023/" has a length of 16, differs near " (2" (index 9)."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ParserTests/SlashSeparatedYearParserFixture.cs b/src/NzbDrone.Core.Test/ParserTests/SlashSeparatedYearParserFixture.cs
new file mode 100644
index 0000000..78ca9e3
--- /dev/null
+++ b/src/NzbDrone.Core.Test/ParserTests/SlashSeparatedYearParserFixture.cs
@@ -0,0 +1,31 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Core.Test.Framework;
+
+namespace NzbDrone.Core.Test.ParserTests
+{
+    [TestFixture]
+    public class SlashSeparatedYearParserFixture : CoreTest
+    {
+        [TestCase("Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p/ESP/EAC3 5.1/ING/EAC3 5.1 Atmos/SUBS) SPWEB", "Star Wars Tripulación Perdida", 1, 7)]
+        public void should_parse_series_title_without_year_and_open_bracket_for_slash_separated_release(string postTitle, string title, int seasonNumber, int episodeNumber)
+        {
+            var result = Parser.Parser.ParseTitle(postTitle);
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().Be(title);
+            result.SeasonNumber.Should().Be(seasonNumber);
+            result.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(episodeNumber);
+        }
+
+        [TestCase("Show Name (2023/S02E03/WEB-DL/1080p/ENG) GRP", "Show Name", 2, 3)]
+        [TestCase("Show Name (2023/S10E12/HDTV/720p) GRP", "Show Name", 10, 12)]
+        public void should_parse_series_title_without_year_for_other_slash_separated_releases(string postTitle, string title, int seasonNumber, int episodeNumber)
+        {
+            var result = Parser.Parser.ParseTitle(postTitle);
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().Be(title);
+            result.SeasonNumber.Should().Be(seasonNumber);
+            result.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(episodeNumber);
+        }
+    }
+}
````
