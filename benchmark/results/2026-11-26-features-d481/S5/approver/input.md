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

- **V1** `Parser.ReportTitleRegex` (`src/NzbDrone.Core/Parser/Parser.cs:56`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.ParserTests.UnclosedYearParenthesisParserFixture.should_not_include_year_with_slash_separated_tags_in_series_title`
- **V2** `ParsingService._logger` (`src/NzbDrone.Core/Parser/ParsingService.cs:30`): the data the starting point holds. **Answer:** not needed: Only the logger; it just logs the series title the parser produced.
- **V3** `ParsedEpisodeInfo.SeriesTitle` (`src/NzbDrone.Core/Parser/Model/ParsedEpisodeInfo.cs:13`): the data the starting point holds. **Answer:** test 2 `NzbDrone.Core.Test.ParserTests.UnclosedYearParenthesisParserFixture.should_not_include_year_with_slash_separated_tags_in_series_title_for_another_series`
- **V4** `Parser.ParseTitle` (`src/NzbDrone.Core/Parser/Parser.cs:692`): reads `Parser.ReportTitleRegex`. **Answer:** test 1 `NzbDrone.Core.Test.ParserTests.UnclosedYearParenthesisParserFixture.should_not_include_year_with_slash_separated_tags_in_series_title`
- **V5** `ParsingService.ctor` (`src/NzbDrone.Core/Parser/ParsingService.cs:32`): reads `ParsingService._logger`. **Answer:** not needed: Constructor wiring only.
- **V6** `ParsingService.FindSeries` (`src/NzbDrone.Core/Parser/ParsingService.cs:368`): reads `ParsingService._logger`. **Answer:** not needed: Looks up the series by the parsed title; it is correct once the parser returns the title without the year.
- **V7** `ParsingService.GetAnimeEpisodes` (`src/NzbDrone.Core/Parser/ParsingService.cs:532`): reads `ParsingService._logger`. **Answer:** not needed: Only logs; unaffected by title parsing.
- **V8** `ParsingService.GetSeriesByAllTitles` (`src/NzbDrone.Core/Parser/ParsingService.cs:75`): reads `ParsingService._logger`. **Answer:** not needed: Title lookup, correct once the parsed title is fixed.
- **V9** `ParsingService.GetStandardEpisodes` (`src/NzbDrone.Core/Parser/ParsingService.cs:605`): reads `ParsingService._logger`. **Answer:** not needed: Only logs; unaffected.
- **V10** `ParsingService.ParseSpecialEpisodeTitle` (`src/NzbDrone.Core/Parser/ParsingService.cs:327`): reads `ParsingService._logger`. **Answer:** not needed: Special-episode title parsing, not the year-in-parenthesis case.
- **V11** `ParsingService.ParseSpecialEpisodeTitle` (`src/NzbDrone.Core/Parser/ParsingService.cs:276`): reads `ParsingService._logger`. **Answer:** not needed: Special-episode title parsing, not the year-in-parenthesis case.
- **V12** `ReleaseResourceMapper.ToResource` (`src/Sonarr.Api.V3/Indexers/ReleaseResource.cs:99`): reads `ParsedEpisodeInfo.SeriesTitle`. **Answer:** not needed: Only copies the parsed title into the API resource.
- **V13** `CustomFormatCalculationService.ParseCustomFormat` (`src/NzbDrone.Core/CustomFormats/CustomFormatCalculationService.cs:61`): reads `ParsedEpisodeInfo.SeriesTitle`. **Answer:** not needed: Custom formats read the title but do not change how it is parsed.
- **V14** `CustomFormatCalculationService.ParseCustomFormat` (`src/NzbDrone.Core/CustomFormats/CustomFormatCalculationService.cs:87`): reads `ParsedEpisodeInfo.SeriesTitle`. **Answer:** not needed: Custom formats read the title but do not change how it is parsed.
- **V15** `CustomFormatCalculationService.ParseCustomFormat` (`src/NzbDrone.Core/CustomFormats/CustomFormatCalculationService.cs:170`): reads `ParsedEpisodeInfo.SeriesTitle`. **Answer:** not needed: Custom formats read the title but do not change how it is parsed.
- **V16** `EpisodeService.GetEpisodes` (`src/NzbDrone.Core/Tv/EpisodeService.cs:67`): `ManualImportService.Execute` calls it with the value (through `IEpisodeService.GetEpisodes`); leaves the app here: reads the table `Episodes` (the value may be in the query). **Answer:** not needed: Downstream episode lookup, correct once the series is matched.
- **V17** `SeriesService.GetSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:62`): `ManualImportService.Execute` calls it with the value (through `ISeriesService.GetSeries`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Downstream series lookup, correct once the title is fixed.
- **V18** `DownloadHistoryService.Handle` (`src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:165`): handles the event `ManualImportService.Execute` publishes; leaves the app here: saves to the table `DownloadHistory`. **Answer:** not needed: History saving, unrelated to title parsing.
- **V19** `SeriesRepository.FindByImdbId` (`src/NzbDrone.Core/Tv/SeriesRepository.cs:77`): `SeriesService.FindByImdbId` calls it with the value (through `ISeriesRepository.FindByImdbId`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Lookup by IMDb id, not by title.
- **V20** `SeriesRepository.FindByTitle` (`src/NzbDrone.Core/Tv/SeriesRepository.cs:36`): `SeriesService.FindByTitle` calls it with the value (through `ISeriesRepository.FindByTitle`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Repository title query; it needs no change once the parsed title is right.
- **V21** `SeriesRepository.FindByTitle` (`src/NzbDrone.Core/Tv/SeriesRepository.cs:46`): `SeriesService.FindByTitle` calls it with the value (through `ISeriesRepository.FindByTitle`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Repository title query; it needs no change once the parsed title is right.
- **V22** `SeriesRepository.FindByTvRageId` (`src/NzbDrone.Core/Tv/SeriesRepository.cs:72`): `SeriesService.FindByTvRageId` calls it with the value (through `ISeriesRepository.FindByTvRageId`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Lookup by TVRage id, not by title.
- **V23** `SeriesRepository.FindByTvdbId` (`src/NzbDrone.Core/Tv/SeriesRepository.cs:67`): `SeriesService.FindByTvdbId` calls it with the value (through `ISeriesRepository.FindByTvdbId`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Lookup by TVDB id, not by title.
- **V24** `EpisodeRepository.Find` (`src/NzbDrone.Core/Tv/EpisodeRepository.cs:59`): `EpisodeService.FindEpisode` calls it with the value (through `IEpisodeRepository.Find`); leaves the app here: reads the table `Episodes` (the value may be in the query). **Answer:** not needed: Episode lookup by numbers, unaffected.
- **V25** `EpisodeRepository.Find` (`src/NzbDrone.Core/Tv/EpisodeRepository.cs:53`): `EpisodeService.FindEpisode` calls it with the value (through `IEpisodeRepository.Find`); leaves the app here: reads the table `Episodes` (the value may be in the query). **Answer:** not needed: Episode lookup by numbers, unaffected.

## 1. unit: `NzbDrone.Core.Test.ParserTests.UnclosedYearParenthesisParserFixture.should_not_include_year_with_slash_separated_tags_in_series_title`

- **Shows:** "Just identify the Series without the year:"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/UnclosedYearParenthesisParserFixture.cs` line 16: `result.SeriesTitle.Should().Be("Star Wars Tripulación Perdida");`
- **Why this level:** The series title comes from Parser.ParseTitle, a pure function, so a unit test shows it.
- **Fails today with:** "Expected string to be "Star Wars Tripulación Perdida" with a length of 29, but "Star Wars Tripulación Perdida (2024/" has a length of 36, differs near " (2" (index 29)."

## 2. unit: `NzbDrone.Core.Test.ParserTests.UnclosedYearParenthesisParserFixture.should_not_include_year_with_slash_separated_tags_in_series_title_for_another_series`

- **Shows:** "Just identify the Series without the year:"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/UnclosedYearParenthesisParserFixture.cs` line 25: `result.SeriesTitle.Should().Be("Series Title");`
- **Why this level:** Same parser rule on a shorter title, also checking season and episode are still read.
- **Fails today with:** "Expected string to be "Series Title" with a length of 12, but "Series Title (2024/" has a length of 19, differs near " (2" (index 12)."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ParserTests/UnclosedYearParenthesisParserFixture.cs b/src/NzbDrone.Core.Test/ParserTests/UnclosedYearParenthesisParserFixture.cs
new file mode 100644
index 0000000..06636f9
--- /dev/null
+++ b/src/NzbDrone.Core.Test/ParserTests/UnclosedYearParenthesisParserFixture.cs
@@ -0,0 +1,30 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Core.Test.Framework;
+
+namespace NzbDrone.Core.Test.ParserTests
+{
+    [TestFixture]
+    public class UnclosedYearParenthesisParserFixture : CoreTest
+    {
+        [Test]
+        public void should_not_include_year_with_slash_separated_tags_in_series_title()
+        {
+            var result = Parser.Parser.ParseTitle("Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p/ESP/EAC3 5.1/ING/EAC3 5.1 Atmos/SUBS) SPWEB");
+
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().Be("Star Wars Tripulación Perdida");
+        }
+
+        [Test]
+        public void should_not_include_year_with_slash_separated_tags_in_series_title_for_another_series()
+        {
+            var result = Parser.Parser.ParseTitle("Series Title (2024/S02E03/WEB-DL/1080p/ESP) SPWEB");
+
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().Be("Series Title");
+            result.SeasonNumber.Should().Be(2);
+            result.EpisodeNumbers.Should().BeEquivalentTo(new[] { 3 });
+        }
+    }
+}
````
