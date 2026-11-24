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

## 1. unit: `NzbDrone.Core.Test.ParserTests.SingleEpisodeParserFixture.should_parse_series_title_with_unclosed_year_parenthesis_and_slash_separators`

- **Shows:** "Just identify the Series without the year:"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/SingleEpisodeParserFixture.cs` line 247: `result.SeriesTitle.Should().Be(title);`
- **Why this level:** The title is decided by Parser.ParseTitle alone, so a unit test shows it without storage or HTTP.
- **Fails today with:** "Expected string to be "Star Wars Tripulación Perdida" with a length of 29, but "Star Wars Tripulación Perdida (2024/" has a length of 36"


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ParserTests/SingleEpisodeParserFixture.cs b/src/NzbDrone.Core.Test/ParserTests/SingleEpisodeParserFixture.cs
index 42d4782..84b17af 100644
--- a/src/NzbDrone.Core.Test/ParserTests/SingleEpisodeParserFixture.cs
+++ b/src/NzbDrone.Core.Test/ParserTests/SingleEpisodeParserFixture.cs
@@ -235,5 +235,16 @@ public void should_parse_split_episode(string postTitle, string title, int seaso
             result.FullSeason.Should().BeFalse();
             result.IsSplitEpisode.Should().BeTrue();
         }
+
+        [TestCase("Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p/ESP/EAC3 5.1/ING/EAC3 5.1 Atmos/SUBS) SPWEB", "Star Wars Tripulación Perdida", 1, 7)]
+        public void should_parse_series_title_with_unclosed_year_parenthesis_and_slash_separators(string postTitle, string title, int seasonNumber, int episodeNumber)
+        {
+            var result = Parser.Parser.ParseTitle(postTitle);
+            result.Should().NotBeNull();
+            result.SeasonNumber.Should().Be(seasonNumber);
+            result.EpisodeNumbers.Should().HaveCount(1);
+            result.EpisodeNumbers.First().Should().Be(episodeNumber);
+            result.SeriesTitle.Should().Be(title);
+        }
     }
 }
````
