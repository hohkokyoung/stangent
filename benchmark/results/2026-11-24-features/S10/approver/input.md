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

# The ticket: FEAT-11

## Summary

````text
Parse Polish tracker naming conventions
````

## Description

````text
### Is there an existing issue for this?

- [x] I have searched the existing open and closed issues

### Current Behavior

Releases from Polish trackers are frequently rejected during interactive or automated searches with parsing errors such as:
- `Unknown Series` / `TheTVDB: unknown`
- `Unable to parse release`
- `Unable to identify correct episode(s) using release name and scene mappings`

Specific parsing failure cases:
1. Double titles separated by slashes with bracketed episode numbering (e.g., `Latarnie / Lanterns [S01E02]`) fail series matching completely.
2. Season packs using Polish terminology like `[Sezon 3]` or bracketed seasons like `[S01]` fail season recognition and are hidden under the "Season Pack" interactive filter.
3. Titles containing numerical series names combined with standard brackets like `1670 (2026) (S03)` are misinterpreted as `16x70` (Season 16, Episode 70).
4. Years surrounded by asterisks (e.g., `*2024*`) prevent season/episode identification when combined with bracketed tags `[S01]`.

### Expected Behavior

Sonarr's parser should correctly extract the series title, season, and episode numbering across standard non-scene and regional tracker formatting conventions, specifically:
- Strip or recognize secondary localized titles separated by `/`
- Parse bracketed season/episode tags like `[S01]`, `[S01E02]`, and localized tags like `[Sezon 3]`
- Properly isolate 4-digit titles (like `1670`) from following year/season tags
- Ignore surrounding decorative symbols such as asterisks `*`

Examples of failed release titles:
1. `Latarnie / Lanterns [S01E02] [MULTI] [1080p] [HMAX] [WEB-DL] [H.264] [DDP5.1.Atmos-K83] [Lektor i Napisy PL]`
   - Expected: Series: `Lanterns`, Season: `01`, Episode: `02`
2. `1670 [Sezon 3] [1080p] [NF] [WEB-DL] [H264] [DDP5.1.Atmos-K83] [Serial Polski]`
   - Expected: Series: `1670`, Season Pack: `Season 03`
3. `1670 (2026) (S03) [MULTi] [1080p] [NF] [WEB-DL] [H.264] [DD5.1-RX] [Serial polski]`
   - Expected: Series: `1670`, Season Pack: `Season 03` (not `16x70`)
4. `KAOS *2024* [S01] [10Bit HDR] [1080p.WEB-DL.H265.EAC3-FT] [ENG-Lektor PL] [Alusia]`
   - Expected: Series: `KAOS`, Year: `2024`, Season Pack: `Season 01`

### Steps To Reproduce

1. Perform an Interactive Search for any of the above releases.
2. Observe parser rejection reasons in the release details popup.

<img width="1585" height="911" alt="Image" src="https://github.com/user-attachments/assets/4c2dd0c2-7a01-42c3-ad7f-250e3f6d20d8" />

### Environment

- OS: Synology DS1621 - Container Menager 
- Sonarr: 4.0.19.2979 — 26 Jun 2026
- Docker Install: Yes
- Using Reverse Proxy: Yes
- Browser: Chrome
- Database:

### What branch are you running?

Main

### Trace Logs

```text
2026-08-27 11:45:58.9|Info|ReleaseSearchService|Searching indexers for [Lanterns : S01E02]. 4 active indexers
2026-08-27 11:46:00.3|Trace|TorznabRssParser|Parsed: Latarnie / Lanterns [S01E02] [MULTi] [2160p] [AMZN] [WEB-DL] [DV] [HDR] [H.265] [DDP5.1.Atmos-K83] [Lektor i Napisy PL]
2026-08-27 11:46:03.3|Debug|ReleaseSearchService|Total of 21 reports were found for [Lanterns : S01E02] from 4 indexers
2026-08-27 11:46:03.6|Info|DownloadDecisionMaker|Processing 21 releases
2026-08-27 11:46:03.9|Debug|DownloadDecisionMaker|Processing release 'Latarnie / Lanterns [S01E02] [MULTi] [2160p] [AMZN] [WEB-DL] [DV] [HDR] [H.265] [DDP5.1.Atmos-K83] [Lektor i Napisy PL]' from 'Devil-Torrents (Prowlarr)'
2026-08-27 11:46:03.9|Debug|Parser|Parsing string 'Latarnie / Lanterns [S01E02] [MULTi] [2160p] [AMZN] [WEB-DL] [DV] [HDR] [H.265] [DDP5.1.Atmos-K83] [Lektor i Napisy PL]'
2026-08-27 11:46:03.9|Trace|Parser|(?:.*(?:^))(?<title>.*?)[-._ ]+\[S(?<season>(?<!\d+)\d{2}(?!\d+))(?:[E-]{1,2}(?<episode>(?<!\d+)\d{2}(?!\d+)))+\]
2026-08-27 11:46:03.9|Debug|Parser|Episode Parsed. Latarnie / Lanterns - S01E02 
2026-08-27 11:46:03.9|Debug|Parser|Languages parsed: Polish
2026-08-27 11:46:03.9|Debug|QualityParser|Trying to parse quality for 'Latarnie / Lanterns [S01E02] [MULTi] [2160p] [AMZN] [WEB-DL] [DV] [HDR] [H.265] [DDP5.1.Atmos-K83] [Lektor i Napisy PL]'
2026-08-27 11:46:03.9|Debug|Parser|Quality parsed: WEBDL-2160p v1
2026-08-27 11:46:03.9|Debug|Parser|Release Group parsed: K83
2026-08-27 11:46:03.9|Debug|ParsingService|No matching series Latarnie / Lanterns
2026-08-27 11:46:03.9|Debug|DownloadDecisionMaker|Release 'Latarnie / Lanterns [S01E02] [MULTi] [2160p] [AMZN] [WEB-DL] [DV] [HDR] [H.265] [DDP5.1.Atmos-K83] [Lektor i Napisy PL]' from 'Devil-Torrents (Prowlarr)' rejected for the following reasons: [Permanent] Unknown Series
````

# The acceptance tests

# Acceptance tests for FEAT-11 (written)

No browser level here for this code.

## 1. unit: `NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_parse_double_title_with_bracketed_episode`

- **Shows:** "Double titles separated by slashes with bracketed episode numbering (e.g., `Latarnie / Lanterns [S01E02]`) fail series matching completely."
- **Where:** `src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs` line 16: `result.SeriesTitle.Should().Be("Lanterns");`
- **Why this level:** Parser.ParseTitle decides the series title, so a unit test on it is the lowest level.
- **Fails today with:** "Expected string to be the same string, but they differ at index 2"

## 2. unit: `NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_parse_sezon_season_pack`

- **Shows:** "Season packs using Polish terminology like `[Sezon 3]` or bracketed seasons like `[S01]` fail season recognition and are hidden under the "Season Pack" interactive filter."
- **Where:** `src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs` line 27: `result.SeriesTitle.Should().Be("1670");`
- **Why this level:** The parser alone decides the season and the full-season flag.
- **Fails today with:** "Expected string to be "1670" with a length of 4, but "" has a length of 0"

## 3. unit: `NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_not_parse_numeric_title_with_bracketed_season_as_episode`

- **Shows:** "Titles containing numerical series names combined with standard brackets like `1670 (2026) (S03)` are misinterpreted as `16x70` (Season 16, Episode 70)."
- **Where:** `src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs` line 38: `result.SeriesTitle.Should().Be("1670");`
- **Why this level:** The parser alone decides how the title, season and episode are split.
- **Fails today with:** "Expected string to be the same string, but they differ at index 4"

## 4. unit: `NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_parse_season_pack_with_asterisk_year`

- **Shows:** "Years surrounded by asterisks (e.g., `*2024*`) prevent season/episode identification when combined with bracketed tags `[S01]`."
- **Where:** `src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs` line 50: `result.SeriesTitle.Should().Be("KAOS");`
- **Why this level:** The parser alone decides the title, year and season.
- **Fails today with:** "Expected string to be the same string, but they differ at index 4"


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs b/src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs
new file mode 100644
index 0000000..43d189d
--- /dev/null
+++ b/src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs
@@ -0,0 +1,56 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Core.Test.Framework;
+
+namespace NzbDrone.Core.Test.ParserTests
+{
+    [TestFixture]
+    public class PolishTrackerParserFixture : CoreTest
+    {
+        [Test]
+        public void should_parse_double_title_with_bracketed_episode()
+        {
+            var result = Parser.Parser.ParseTitle("Latarnie / Lanterns [S01E02] [MULTI] [1080p] [HMAX] [WEB-DL] [H.264] [DDP5.1.Atmos-K83] [Lektor i Napisy PL]");
+
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().Be("Lanterns");
+            result.SeasonNumber.Should().Be(1);
+            result.EpisodeNumbers.Should().BeEquivalentTo(new[] { 2 });
+        }
+
+        [Test]
+        public void should_parse_sezon_season_pack()
+        {
+            var result = Parser.Parser.ParseTitle("1670 [Sezon 3] [1080p] [NF] [WEB-DL] [H264] [DDP5.1.Atmos-K83] [Serial Polski]");
+
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().Be("1670");
+            result.SeasonNumber.Should().Be(3);
+            result.FullSeason.Should().BeTrue();
+        }
+
+        [Test]
+        public void should_not_parse_numeric_title_with_bracketed_season_as_episode()
+        {
+            var result = Parser.Parser.ParseTitle("1670 (2026) (S03) [MULTi] [1080p] [NF] [WEB-DL] [H.264] [DD5.1-RX] [Serial polski]");
+
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().Be("1670");
+            result.SeasonNumber.Should().Be(3);
+            result.EpisodeNumbers.Should().BeEmpty();
+            result.FullSeason.Should().BeTrue();
+        }
+
+        [Test]
+        public void should_parse_season_pack_with_asterisk_year()
+        {
+            var result = Parser.Parser.ParseTitle("KAOS *2024* [S01] [10Bit HDR] [1080p.WEB-DL.H265.EAC3-FT] [ENG-Lektor PL] [Alusia]");
+
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().Be("KAOS");
+            result.SeriesTitleInfo.Year.Should().Be(2024);
+            result.SeasonNumber.Should().Be(1);
+            result.FullSeason.Should().BeTrue();
+        }
+    }
+}
````
