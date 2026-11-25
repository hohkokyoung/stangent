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

# The ticket: FEAT-6

## Summary

````text
Recognize title pattern "S1E1-8 of 8" as full season
````

## Description

````text
### Is there an existing issue for this?

- [X] I have searched the existing open and closed issues

### Is your feature request related to a problem? Please describe

I'm using prowlarr's rutracker indexer and almost all the releases there contain this format `S1E1-8 of 8`. This format is recognized by prowlarr - see [here](https://github.com/Prowlarr/Prowlarr/blob/b29bc923fc870b9f2c0582ca20db0d16adb541d5/src/NzbDrone.Core/Indexers/Definitions/RuTracker.cs#L1724). But sonarr returns `"fullSeason": false` for such releases and they are not grabbed automatically because of that.

### Describe the solution you'd like

The solution I'd like is for sonarr to consider releases of format `S$1E$2-$3 of $4`, where `$3` is equal to `$4`, to be full season.

### Describe alternatives you've considered

I considered modifying some configuration either in Prowlarr or Sonarr which would instruct it to replace `S1E1-8 of 8` with `S1`. However I haven't found such configuration. If it exists and you can point me to it I would happily use it.

### Anything else?

_No response_
````

# The acceptance tests

# Acceptance tests for FEAT-6 (written)

No browser level here for this code.

## 1. unit: `NzbDrone.Core.Test.ParserTests.EpisodeRangeOfTotalParserFixture.should_parse_episode_range_covering_all_episodes_as_full_season`

- **Shows:** "The solution I'd like is for sonarr to consider releases of format `S$1E$2-$3 of $4`, where `$3` is equal to `$4`, to be full season."
- **Where:** `src/NzbDrone.Core.Test/ParserTests/EpisodeRangeOfTotalParserFixture.cs` line 18: `result.FullSeason.Should().BeTrue();`
- **Why this level:** Parser.ParseTitle decides FullSeason for one title string, so a unit test shows it.
- **Fails today with:** "Expected boolean to be true, but found False."

## 2. unit: `NzbDrone.Core.Test.ParserTests.EpisodeRangeOfTotalParserFixture.should_parse_other_season_and_totals_as_full_season`

- **Shows:** "The solution I'd like is for sonarr to consider releases of format `S$1E$2-$3 of $4`, where `$3` is equal to `$4`, to be full season."
- **Where:** `src/NzbDrone.Core.Test/ParserTests/EpisodeRangeOfTotalParserFixture.cs` line 29: `result.FullSeason.Should().BeTrue();`
- **Why this level:** Same parser rule on other season numbers and totals, still decided by ParseTitle alone.
- **Fails today with:** "Expected boolean to be true, but found False."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ParserTests/EpisodeRangeOfTotalParserFixture.cs b/src/NzbDrone.Core.Test/ParserTests/EpisodeRangeOfTotalParserFixture.cs
new file mode 100644
index 0000000..1533151
--- /dev/null
+++ b/src/NzbDrone.Core.Test/ParserTests/EpisodeRangeOfTotalParserFixture.cs
@@ -0,0 +1,32 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Core.Test.Framework;
+
+namespace NzbDrone.Core.Test.ParserTests
+{
+    [TestFixture]
+    public class EpisodeRangeOfTotalParserFixture : CoreTest
+    {
+        [TestCase("Series Title S1E1-8 of 8 1080p WEB-DL", "Series Title", 1)]
+        [TestCase("Series.Title.S1E1-8.of.8.1080p.WEB-DL-GRP", "Series Title", 1)]
+        public void should_parse_episode_range_covering_all_episodes_as_full_season(string postTitle, string title, int season)
+        {
+            var result = Parser.Parser.ParseTitle(postTitle);
+            result.Should().NotBeNull();
+            result.SeasonNumber.Should().Be(season);
+            result.SeriesTitle.Should().Be(title);
+            result.FullSeason.Should().BeTrue();
+        }
+
+        [TestCase("Series Title S2E1-12 of 12 1080p WEB-DL", "Series Title", 2)]
+        [TestCase("Series Title S01E01-10 of 10 720p HDTV", "Series Title", 1)]
+        public void should_parse_other_season_and_totals_as_full_season(string postTitle, string title, int season)
+        {
+            var result = Parser.Parser.ParseTitle(postTitle);
+            result.Should().NotBeNull();
+            result.SeasonNumber.Should().Be(season);
+            result.SeriesTitle.Should().Be(title);
+            result.FullSeason.Should().BeTrue();
+        }
+    }
+}
````

# Code refused your previous answer

test 1: a change must say what should change

Your previous answer:

```json
{"tests":[{"n":1,"verdict":"change","why":"Asserts SeriesTitle and SeasonNumber too, and the dotted-title case pins title normalization the ticket doesn't mention. Keep the FullSeason=true check and season number, but drop the extra title-format detail or keep only the plain space-separated case. Also add a test that S1E1-8 of 8 is full season is only for equal range end and total (see missing)."},{"n":2,"verdict":"keep","why":"Checks the ticket's rule on other seasons and totals (S2E1-12 of 12, S01E01-10 of 10). The season and title checks are reasonable, and the test would pass once the feature is built."}],"missing":["A negative test where the range end differs from the total (e.g. S1E1-4 of 8) must NOT be full season; the ticket limits the rule to $3 equal to $4.","A test for a range that doesn't start at episode 1 but ends at the total (e.g. S1E3-8 of 8). The ticket's pattern uses $2 generically, so its expected result should be decided. This is a lower-priority gap."]}
```
