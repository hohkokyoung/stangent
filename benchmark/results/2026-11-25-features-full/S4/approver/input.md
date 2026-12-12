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

# The ticket: FEAT-4

## Summary

````text
Add original language parsing in title
````

## Description

````text
### Is there an existing issue for this?

- [x] I have searched the existing open and closed issues

### Is your feature request related to a problem? Please describe

Many multilanguage releases don't explicitly mention the included languages, but rather the original language plus the translated language. For example, instead of "rus + eng" they write "rus + original".
And very often in such cases, only the explicitly stated language is detected.

For example, the following release detects only Russian despite clearly stating that the original language (English) is included.
`Beef / S1E1-10 of 10 [2023, HEVC, HDR10, Dolby Vision, WEB-DL 2160p] [Hybrid] 3 XX + Original + RUS`
![image](https://github.com/Sonarr/Sonarr/assets/52584161/6b9e1b8a-19d9-4351-9d49-728ce2ac2266)

A lot of titles in indexers like RuTracker are built like this after checking "Strip Russian letters" and "Add RUS to titles" in Prowlarr or Jackett.

### Describe the solution you'd like

The simplest solution would be to parse "Original" or "ORIG" or similar expressions in release titles in the exact same way as any other language like "ENG" or "ITA".

### Describe alternatives you've considered

It is possible to manually add a custom profile for detecting original language in release titles, but release title conditions are not quite compatible with language conditions.
For example if I create a custom format with at two conditions: French Language and "Original" in title, it will still require at least both conditions to comply, because at least a language match and at least a title match is required, and not a single one.
I know it is doable with multiple conditions, but overall it is just a mess, with treating languages as other traits.

### Anything else?

#2854 
This issue solves part of the common problem with multilanguage releases when not all languages are stated explicitly. But I feel like original language parsing is an obvious and a simple fix to small issues like in my example.
````

# The acceptance tests

# Acceptance tests for FEAT-4 (written)

No browser level here for this code.

## Where the value goes (D458)

The places the graph says the value may reach (🟡: it records calls, not which argument carries what), each answered by the test writer. Check that the places this feature must change have a test.

- **V1** `LanguageParser.Logger` (`src/NzbDrone.Core/Parser/LanguageParser.cs:16`): the data the starting point holds. **Answer:** not needed: Logger is only used for trace messages and doesn't change what is parsed.
- **V2** `Language.German` (`src/NzbDrone.Core/Languages/Language.cs:77`): the data the starting point holds. **Answer:** not needed: The German enum value only matters to the existing German DL rule, not to this ticket.
- **V3** `Language.Original` (`src/NzbDrone.Core/Languages/Language.cs:120`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.ParserTests.OriginalLanguageParserFixture.should_parse_original_word_as_original_language`
- **V4** `LanguageParser.ParseLanguageTags` (`src/NzbDrone.Core/Parser/LanguageParser.cs:318`): reads `LanguageParser.Logger`. **Answer:** not needed: Subtitle tag parsing is unrelated to release-title languages.
- **V5** `LanguageParser.ParseLanguages` (`src/NzbDrone.Core/Parser/LanguageParser.cs:38`): reads `LanguageParser.Logger`. **Answer:** test 2 `NzbDrone.Core.Test.ParserTests.OriginalLanguageParserFixture.should_parse_orig_as_original_language`
- **V6** `LanguageParser.ParseSubtitleLanguage` (`src/NzbDrone.Core/Parser/LanguageParser.cs:217`): reads `LanguageParser.Logger`. **Answer:** not needed: Subtitle file language parsing is unrelated to this ticket.
- **V7** `LanguageParser.ParseSubtitleLanguageInformation` (`src/NzbDrone.Core/Parser/LanguageParser.cs:262`): reads `LanguageParser.Logger`. **Answer:** not needed: Subtitle information parsing is unrelated to this ticket.
- **V8** `IsoLanguages.All` (`src/NzbDrone.Core/Parser/IsoLanguages.cs:11`): is worked out from `Language.German`. **Answer:** not needed: The ISO language list does not change when Original is parsed from a title.
- **V9** `LanguageParser.RegexLanguage` (`src/NzbDrone.Core/Parser/LanguageParser.cs:337`): reads `Language.German`. **Answer:** not needed: The regex language lookup is not needed; Original can be added in ParseLanguages.
- **V10** `Language.All` (`src/NzbDrone.Core/Languages/Language.cs:122`): is worked out from `Language.German`. **Answer:** not needed: The language list is unchanged by this ticket.
- **V11** `LanguageSpecification.IsSatisfiedByWithNegate` (`src/NzbDrone.Core/CustomFormats/Specifications/LanguageSpecification.cs:60`): reads `Language.Original`. **Answer:** not needed: Custom format matching already handles Language.Original.
- **V12** `LanguageSpecification.IsSatisfiedByWithoutNegate` (`src/NzbDrone.Core/CustomFormats/Specifications/LanguageSpecification.cs:46`): reads `Language.Original`. **Answer:** not needed: Custom format matching already handles Language.Original.
- **V13** `AggregateLanguages.Aggregate` (`src/NzbDrone.Core/Download/Aggregation/Aggregators/AggregateLanguages.cs:25`): reads `Language.Original`. **Answer:** not needed: Aggregate already resolves Language.Original; the ticket only needs the parser to emit it.
- **V14** `EnumerableExtensions.Empty` (`src/NzbDrone.Common/Extensions/IEnumerableExtensions.cs:91`): `LanguageParser.ParseLanguageTags` calls it with the value (a helper called from 94 places: not walked on). **Answer:** not needed: Generic Empty helper is unaffected.
- **V15** `parse_language_tags_from_existing_subtitle_files.UpdateLanguageTags` (`src/NzbDrone.Core/Datastore/Migration/195_parse_language_tags_from_existing_subtitle_files.cs:18`): calls `LanguageParser.ParseLanguageTags`, and gets what it returns. **Answer:** not needed: The migration parses subtitle tags, not release titles.
- **V16** `SeriesService.GetSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:67`): `PendingReleaseService.IncludeRemoteEpisodes` calls it with the value (through `ISeriesService.GetSeries`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Series lookup is unrelated to language parsing.
- **V17** `EpisodeService.GetEpisodes` (`src/NzbDrone.Core/Tv/EpisodeService.cs:67`): `ManualImportService.ReprocessItem` calls it with the value (through `IEpisodeService.GetEpisodes`); leaves the app here: reads the table `Episodes` (the value may be in the query). **Answer:** not needed: Episode lookup is unrelated to language parsing.
- **V18** `SeriesService.GetSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:62`): `ManualImportService.ReprocessItem` calls it with the value (through `ISeriesService.GetSeries`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Series lookup is unrelated to language parsing.
- **V19** `ImportScriptService.TryImport` (`src/NzbDrone.Core/MediaFiles/ScriptImportDecider.cs:113`): calls `IsoLanguages.Get`, and gets what it returns; leaves the app here: reads the table `Tags` (the value may be in the query). **Answer:** not needed: Script import is unrelated to release-title language parsing.
- **V20** `IndexerRepository.FindByName` (`src/NzbDrone.Core/Indexers/IndexerRepository.cs:20`): `IndexerFactory.FindByName` calls it with the value (through `IIndexerRepository.FindByName`); leaves the app here: reads the table `Indexers` (the value may be in the query). **Answer:** not needed: Indexer lookup is unrelated to this ticket.
- **V21** `SeriesRepository.FindByTitle` (`src/NzbDrone.Core/Tv/SeriesRepository.cs:36`): `SeriesService.FindByTitle` calls it with the value (through `ISeriesRepository.FindByTitle`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Series lookup is unrelated to this ticket.
- **V22** `EpisodeRepository.GetEpisodes` (`src/NzbDrone.Core/Tv/EpisodeRepository.cs:75`): `EpisodeService.FindEpisodeByTitle` calls it with the value (through `IEpisodeRepository.GetEpisodes`); leaves the app here: reads the table `Episodes` (the value may be in the query). **Answer:** not needed: Episode lookup is unrelated to this ticket.
- **V23** `EpisodeRepository.FindEpisodesBySceneNumbering` (`src/NzbDrone.Core/Tv/EpisodeRepository.cs:143`): `EpisodeService.FindEpisodesBySceneNumbering` calls it with the value (through `IEpisodeRepository.FindEpisodesBySceneNumbering`); leaves the app here: reads the table `Episodes` (the value may be in the query). **Answer:** not needed: Episode lookup is unrelated to this ticket.
- **V24** `SeriesRepository.FindByImdbId` (`src/NzbDrone.Core/Tv/SeriesRepository.cs:77`): `SeriesService.FindByImdbId` calls it with the value (through `ISeriesRepository.FindByImdbId`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Series lookup is unrelated to this ticket.
- **V25** `SeriesRepository.FindByTitleInexact` (`src/NzbDrone.Core/Tv/SeriesRepository.cs:55`): `SeriesService.FindByTitleInexact` calls it with the value (through `ISeriesRepository.FindByTitleInexact`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Series lookup is unrelated to this ticket.

## 1. unit: `NzbDrone.Core.Test.ParserTests.OriginalLanguageParserFixture.should_parse_original_word_as_original_language`

- **Shows:** "parse "Original" or "ORIG" or similar expressions in release titles"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/OriginalLanguageParserFixture.cs` line 17: `result.Should().Contain(Language.Original);`
- **Why this level:** LanguageParser.ParseLanguages is a pure parsing rule one class decides.
- **Fails today with:** "Expected collection {Russian} to contain Original."

## 2. unit: `NzbDrone.Core.Test.ParserTests.OriginalLanguageParserFixture.should_parse_orig_as_original_language`

- **Shows:** "parse "Original" or "ORIG" or similar expressions in release titles"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/OriginalLanguageParserFixture.cs` line 26: `result.Should().Contain(Language.Original);`
- **Why this level:** Same parsing rule, the ORIG abbreviation variant, decided by one class.
- **Fails today with:** "Expected collection {Russian} to contain Original."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ParserTests/OriginalLanguageParserFixture.cs b/src/NzbDrone.Core.Test/ParserTests/OriginalLanguageParserFixture.cs
new file mode 100644
index 0000000..01e665e
--- /dev/null
+++ b/src/NzbDrone.Core.Test/ParserTests/OriginalLanguageParserFixture.cs
@@ -0,0 +1,30 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Core.Languages;
+using NzbDrone.Core.Parser;
+using NzbDrone.Core.Test.Framework;
+
+namespace NzbDrone.Core.Test.ParserTests
+{
+    [TestFixture]
+    public class OriginalLanguageParserFixture : CoreTest
+    {
+        [TestCase("Beef / S1E1-10 of 10 [2023, HEVC, HDR10, Dolby Vision, WEB-DL 2160p] [Hybrid] 3 XX + Original + RUS")]
+        [TestCase("Series.Title.S01E01.Original.RUS.1080p.WEB-DL.H264-RlsGrp")]
+        public void should_parse_original_word_as_original_language(string postTitle)
+        {
+            var result = LanguageParser.ParseLanguages(postTitle);
+            result.Should().Contain(Language.Original);
+            result.Should().Contain(Language.Russian);
+        }
+
+        [TestCase("Series.Title.S01E01.ORIG.RUS.1080p.WEB-DL.H264-RlsGrp")]
+        [TestCase("Series Title S01E01 RUS + ORIG 1080p WEB-DL H264-RlsGrp")]
+        public void should_parse_orig_as_original_language(string postTitle)
+        {
+            var result = LanguageParser.ParseLanguages(postTitle);
+            result.Should().Contain(Language.Original);
+            result.Should().Contain(Language.Russian);
+        }
+    }
+}
````
