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

## 1. unit: `NzbDrone.Core.Test.ParserTests.SlashSeparatedYearTitleFixture.should_parse_series_title_without_unclosed_year_bracket`

- **Shows:** "Just identify the Series without the year:"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/SlashSeparatedYearTitleFixture.cs` line 17: `result.SeriesTitle.Should().Be(title);`
- **Why this level:** The parser alone decides the parsed series title, so a unit test on Parser.ParseTitle shows it.
- **Fails today with:** "Expected string to be "Star Wars Tripulación Perdida" with a length of 29, but "Star Wars Tripulación Perdida (2024/" has a length of 36, differs near " (2" (index 29)."

## 2. unit: `NzbDrone.Core.Test.ParserTests.SlashSeparatedYearTitleFixture.should_parse_episode_numbers_with_unclosed_year_bracket`

- **Shows:** "Just identify the Series without the year:"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/SlashSeparatedYearTitleFixture.cs` line 27: `result.SeriesTitle.Should().NotContain("(");`
- **Why this level:** The same parser rule on neighbouring titles: the title has no bracket and the episode number is still found.
- **Fails today with:** "Did not expect string "Star Wars Tripulación Perdida (2024/" to contain "("."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ParserTests/SlashSeparatedYearTitleFixture.cs b/src/NzbDrone.Core.Test/ParserTests/SlashSeparatedYearTitleFixture.cs
new file mode 100644
index 0000000..c2a50d0
--- /dev/null
+++ b/src/NzbDrone.Core.Test/ParserTests/SlashSeparatedYearTitleFixture.cs
@@ -0,0 +1,31 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Core.Test.Framework;
+
+namespace NzbDrone.Core.Test.ParserTests
+{
+    [TestFixture]
+    public class SlashSeparatedYearTitleFixture : CoreTest
+    {
+        [TestCase("Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p/ESP/EAC3 5.1/ING/EAC3 5.1 Atmos/SUBS) SPWEB", "Star Wars Tripulación Perdida")]
+        [TestCase("Star Wars Tripulación Perdida (2024/S01E08/DSNP/WEB-DL/1080p/ESP/EAC3 5.1) SPWEB", "Star Wars Tripulación Perdida")]
+        public void should_parse_series_title_without_unclosed_year_bracket(string postTitle, string title)
+        {
+            var result = Parser.Parser.ParseTitle(postTitle);
+
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().Be(title);
+        }
+
+        [TestCase("Star Wars Tripulación Perdida (2024/S01E07/DSNP/WEB-DL/1080p) SPWEB")]
+        [TestCase("Star Wars Tripulación Perdida (2024/S02E03/WEB-DL/1080p/ESP) SPWEB")]
+        public void should_parse_episode_numbers_with_unclosed_year_bracket(string postTitle)
+        {
+            var result = Parser.Parser.ParseTitle(postTitle);
+
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().NotContain("(");
+            result.EpisodeNumbers.Should().HaveCount(1);
+        }
+    }
+}
````

# Code refused your previous answer

test 2: a change must say what should change

Your previous answer:

```json
{"tests":[{"n":1,"verdict":"keep","why":"Checks that the series title is parsed as 'Star Wars Tripulación Perdida' without the '(2024/' fragment, which is exactly the expected behaviour in the ticket."},{"n":2,"verdict":"change","why":"The test is named for episode numbers but its failing assertion is only the no-'(' check. The ticket doesn't ask for 'no bracket' as a rule, and the EpisodeNumbers count is not what fails. Assert the exact series title 'Star Wars Tripulación Perdida' (and optionally season 1 or 2 and the episode number) so it matches the ticket's expected result. Rename it to say what it checks."}],"missing":[]}
```
