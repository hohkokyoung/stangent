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

## Where the value goes (D458)

The places the graph says the value may reach (🟡: it records calls, not which argument carries what), each answered by the test writer. Check that the places this feature must change have a test.

- **V1** `Parser.ReportTitleRegex` (`src/NzbDrone.Core/Parser/Parser.cs:21`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_parse_polish_season_packs`
- **V2** `Parser.ParseTitle` (`src/NzbDrone.Core/Parser/Parser.cs:674`): reads `Parser.ReportTitleRegex`. **Answer:** test 3 `NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_parse_double_title_with_bracketed_episode`
- **V3** `StringExtensions.ContainsIgnoreCase` (`src/NzbDrone.Common/Extensions/StringExtensions.cs:124`): `Parser.ParseTitle` calls it with the value. **Answer:** not needed: Only a substring check on the title; the ticket's change is in regex matching.
- **V4** `StringExtensions.IsNullOrWhiteSpace` (`src/NzbDrone.Common/Extensions/StringExtensions.cs:98`): `Parser.ParseTitle` calls it with the value (a helper called from 228 places: not walked on). **Answer:** not needed: Null/whitespace check on the input; unaffected by this ticket.
- **V5** `FileExtensions.RemoveFileExtension` (`src/NzbDrone.Core/MediaFiles/FileExtensions.cs:72`): `Parser.ParseTitle` calls it with the value. **Answer:** not needed: Strips file extensions, unrelated to bracketed tags.
- **V6** `LanguageParser.ParseLanguages` (`src/NzbDrone.Core/Parser/LanguageParser.cs:40`): `Parser.ParseTitle` calls it with the value (a helper called from 57 places: not walked on). **Answer:** not needed: Language parsing already yields Polish per the trace log.
- **V7** `Parser.GetReleaseHash` (`src/NzbDrone.Core/Parser/Parser.cs:1226`): `Parser.ParseTitle` calls it with the value. **Answer:** not needed: Release hash extraction, not part of title/season parsing.
- **V8** `Parser.GetSubGroup` (`src/NzbDrone.Core/Parser/Parser.cs:1214`): `Parser.ParseTitle` calls it with the value. **Answer:** not needed: Anime sub-group extraction, not part of this ticket.
- **V9** `Parser.ParseMatchCollection` (`src/NzbDrone.Core/Parser/Parser.cs:926`): `Parser.ParseTitle` calls it with the value. **Answer:** not needed: Consumes the regex match; covered through the ParseTitle tests.
- **V10** `Parser.ValidateBeforeParsing` (`src/NzbDrone.Core/Parser/Parser.cs:1184`): `Parser.ParseTitle` calls it with the value. **Answer:** not needed: Pre-parse validation of the title; these titles already pass it.
- **V11** `QualityParser.ParseQuality` (`src/NzbDrone.Core/Parser/QualityParser.cs:68`): `Parser.ParseTitle` calls it with the value. **Answer:** not needed: Quality parsing already works per the trace log.
- **V12** `QualityParser.ParseQualityName` (`src/NzbDrone.Core/Parser/QualityParser.cs:100`): `Parser.ParseTitle` calls it with the value. **Answer:** not needed: Quality parsing already works per the trace log.
- **V13** `RegexReplace.Replace` (`src/NzbDrone.Core/Parser/RegexReplace.cs:23`): `Parser.ParseTitle` calls it with the value. **Answer:** not needed: Generic regex replace helper, unaffected.
- **V14** `RegexReplace.TryReplace` (`src/NzbDrone.Core/Parser/RegexReplace.cs:35`): `Parser.ParseTitle` calls it with the value. **Answer:** not needed: Generic regex replace helper, unaffected.
- **V15** `ReleaseGroupParser.ParseReleaseGroup` (`src/NzbDrone.Core/Parser/ReleaseGroupParser.cs:28`): `Parser.ParseTitle` calls it with the value. **Answer:** not needed: Release group already parses as K83 per the trace log.
- **V16** `SeriesService.GetSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:64`): `TrackedDownloadService.TrackDownload` calls it with the value (through `ISeriesService.GetSeries`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Downstream series lookup; it works once the parsed title is correct.
- **V17** `EpisodeService.GetEpisodes` (`src/NzbDrone.Core/Tv/EpisodeService.cs:69`): `ManualImportService.Execute` calls it with the value (through `IEpisodeService.GetEpisodes`); leaves the app here: reads the table `Episodes` (the value may be in the query). **Answer:** not needed: Downstream episode lookup, not changed by this ticket.
- **V18** `DownloadHistoryService.Handle` (`src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:165`): handles the event `ManualImportService.Execute` publishes; leaves the app here: saves to the table `DownloadHistory`. **Answer:** not needed: Downstream history saving, not changed by this ticket.
- **V19** `DownloadHistoryRepository.FindByDownloadId` (`src/NzbDrone.Core/Download/History/DownloadHistoryRepository.cs:21`): `DownloadHistoryService.GetLatestGrab` calls it with the value (through `IDownloadHistoryRepository.FindByDownloadId`); leaves the app here: reads the table `DownloadHistory` (the value may be in the query). **Answer:** not needed: Downstream history query, not changed by this ticket.
- **V20** `HistoryRepository.FindByDownloadId` (`src/NzbDrone.Core/History/HistoryRepository.cs:50`): `HistoryService.FindByDownloadId` calls it with the value (through `IHistoryRepository.FindByDownloadId`); leaves the app here: reads the table `History` (the value may be in the query). **Answer:** not needed: Downstream history query, not changed by this ticket.
- **V21** `MediaFileService.Add` (`src/NzbDrone.Core/MediaFiles/MediaFileService.cs:43`): `ImportApprovedEpisodes.Import` calls it with the value (through `IMediaFileService.Add`); leaves the app here: saves to the table `EpisodeFiles`. **Answer:** not needed: Downstream file saving, not changed by this ticket.
- **V22** `MediaFileService.Delete` (`src/NzbDrone.Core/MediaFiles/MediaFileService.cs:60`): `ImportApprovedEpisodes.Import` calls it with the value (through `IMediaFileService.Delete`); leaves the app here: saves to the table `EpisodeFiles`. **Answer:** not needed: Downstream file deletion, not changed by this ticket.
- **V23** `CommandQueueManager.Push` (`src/NzbDrone.Core/Messaging/Commands/CommandQueueManager.cs:101`): `ImportApprovedEpisodes.Import` calls it with the value (through `IManageCommandQueue.Push`); leaves the app here: saves to the table `Commands`. **Answer:** not needed: Downstream command queue, not changed by this ticket.
- **V24** `DownloadHistoryService.Handle` (`src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:124`): handles the event `ImportApprovedEpisodes.Import` publishes; leaves the app here: saves to the table `DownloadHistory`. **Answer:** not needed: Downstream history event handler, not changed by this ticket.
- **V25** `HistoryService.Handle` (`src/NzbDrone.Core/History/HistoryService.cs:196`): handles the event `ImportApprovedEpisodes.Import` publishes; leaves the app here: saves to the table `History`. **Answer:** not needed: Downstream history event handler, not changed by this ticket.

## 1. unit: `NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_parse_polish_season_packs`

- **Shows:** "Parse bracketed season/episode tags like `[S01]`, `[S01E02]`, and localized tags like `[Sezon 3]`"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs` line 49: `result.SeriesTitle.Should().Be(title);`
- **Why this level:** Parser.ParseTitle is a pure function; the season-pack forms ([Sezon 3], (S03), *2024* [S01]) are decided there.
- **Fails today with:** "Expected string to be the same string, but they differ at index 4: ↓ (actual) "KAOS 2024" "KAOS" ↑ (expected)."

## 2. unit: `NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_parse_bracketed_season_pack`

- **Shows:** "Parse bracketed season/episode tags like `[S01]`, `[S01E02]`, and localized tags like `[Sezon 3]`"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs` line 35: `result.Should().NotBeNull();`
- **Why this level:** Variation: a plain title with a different season number in the localized [Sezon N] tag.
- **Fails today with:** "Expected object not to be <null>."

## 3. unit: `NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_parse_double_title_with_bracketed_episode`

- **Shows:** "Strip or recognize secondary localized titles separated by `/`"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs` line 16: `result.SeriesTitle.Should().Be(title);`
- **Why this level:** Title extraction is decided by Parser.ParseTitle alone; tested with the 1080p and 2160p release forms.
- **Fails today with:** "Expected string to be the same string, but they differ at index 2: ↓ (actual) "Latarnie / Lanterns" "Lanterns" ↑ (expected)."

## 4. unit: `NzbDrone.Core.Test.ParserTests.PolishTrackerParserFixture.should_parse_other_double_title_with_bracketed_episode`

- **Shows:** "Strip or recognize secondary localized titles separated by `/`"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs` line 26: `result.SeriesTitle.Should().Be(title);`
- **Why this level:** Variation: a different double title and a two-digit episode number.
- **Fails today with:** "Expected string to be the same string, but they differ at index 0: ↓ (actual) "Kroniki / Chronicles" "Chronicles" ↑ (expected)."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs b/src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs
new file mode 100644
index 0000000..8ea51f3
--- /dev/null
+++ b/src/NzbDrone.Core.Test/ParserTests/PolishTrackerParserFixture.cs
@@ -0,0 +1,55 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Core.Test.Framework;
+
+namespace NzbDrone.Core.Test.ParserTests
+{
+    [TestFixture]
+    public class PolishTrackerParserFixture : CoreTest
+    {
+        [TestCase("Latarnie / Lanterns [S01E02] [MULTI] [1080p] [HMAX] [WEB-DL] [H.264] [DDP5.1.Atmos-K83] [Lektor i Napisy PL]", "Lanterns", 1, 2)]
+        [TestCase("Latarnie / Lanterns [S01E02] [MULTi] [2160p] [AMZN] [WEB-DL] [DV] [HDR] [H.265] [DDP5.1.Atmos-K83] [Lektor i Napisy PL]", "Lanterns", 1, 2)]
+        public void should_parse_double_title_with_bracketed_episode(string postTitle, string title, int season, int episode)
+        {
+            var result = Parser.Parser.ParseTitle(postTitle);
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().Be(title);
+            result.SeasonNumber.Should().Be(season);
+            result.EpisodeNumbers.Should().BeEquivalentTo(new[] { episode });
+        }
+
+        [TestCase("Kroniki / Chronicles [S02E10] [MULTi] [720p] [WEB-DL] [H.264] [AAC-GRP] [Lektor PL]", "Chronicles", 2, 10)]
+        public void should_parse_other_double_title_with_bracketed_episode(string postTitle, string title, int season, int episode)
+        {
+            var result = Parser.Parser.ParseTitle(postTitle);
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().Be(title);
+            result.SeasonNumber.Should().Be(season);
+            result.EpisodeNumbers.Should().BeEquivalentTo(new[] { episode });
+        }
+
+        [TestCase("Serial [Sezon 4] [1080p] [WEB-DL] [H.264] [AAC-GRP] [Lektor PL]", "Serial", 4)]
+        public void should_parse_bracketed_season_pack(string postTitle, string title, int season)
+        {
+            var result = Parser.Parser.ParseTitle(postTitle);
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().Be(title);
+            result.SeasonNumber.Should().Be(season);
+            result.FullSeason.Should().BeTrue();
+            result.EpisodeNumbers.Should().BeEmpty();
+        }
+
+        [TestCase("1670 [Sezon 3] [1080p] [NF] [WEB-DL] [H264] [DDP5.1.Atmos-K83] [Serial Polski]", "1670", 3)]
+        [TestCase("1670 (2026) (S03) [MULTi] [1080p] [NF] [WEB-DL] [H.264] [DD5.1-RX] [Serial polski]", "1670", 3)]
+        [TestCase("KAOS *2024* [S01] [10Bit HDR] [1080p.WEB-DL.H265.EAC3-FT] [ENG-Lektor PL] [Alusia]", "KAOS", 1)]
+        public void should_parse_polish_season_packs(string postTitle, string title, int season)
+        {
+            var result = Parser.Parser.ParseTitle(postTitle);
+            result.Should().NotBeNull();
+            result.SeriesTitle.Should().Be(title);
+            result.SeasonNumber.Should().Be(season);
+            result.FullSeason.Should().BeTrue();
+            result.EpisodeNumbers.Should().BeEmpty();
+        }
+    }
+}
````
