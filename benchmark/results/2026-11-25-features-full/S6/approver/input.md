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

## 1. unit: `NzbDrone.Core.Test.ParserTests.SeasonParserFixture.should_treat_s1e1_8_of_8_as_full_season`

- **Shows:** "consider releases of format `S$1E$2-$3 of $4`, where `$3` is equal to `$4`, to be full season"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/SeasonParserFixture.cs` line 121: `result.FullSeason.Should().BeTrue();`
- **Why this level:** A parsing rule decided by Parser.ParseTitle, so a unit test is the lowest level.
- **Fails today with:** "Expected boolean to be true, but found False."

## 2. unit: `NzbDrone.Core.Test.ParserTests.SeasonParserFixture.should_treat_s02e01_12_of_12_as_full_season`

- **Shows:** "consider releases of format `S$1E$2-$3 of $4`, where `$3` is equal to `$4`, to be full season"
- **Where:** `src/NzbDrone.Core.Test/ParserTests/SeasonParserFixture.cs` line 130: `result.FullSeason.Should().BeTrue();`
- **Why this level:** Variation: two-digit season, dot separators and a larger count, still the same parser rule.
- **Fails today with:** "Expected boolean to be true, but found False."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ParserTests/SeasonParserFixture.cs b/src/NzbDrone.Core.Test/ParserTests/SeasonParserFixture.cs
index 9910d61..08fa0a6 100644
--- a/src/NzbDrone.Core.Test/ParserTests/SeasonParserFixture.cs
+++ b/src/NzbDrone.Core.Test/ParserTests/SeasonParserFixture.cs
@@ -111,5 +111,23 @@ public void should_not_parse_season_folders()
             var result = Parser.Parser.ParseTitle("Season 3");
             result.Should().BeNull();
         }
+
+        [Test]
+        public void should_treat_s1e1_8_of_8_as_full_season()
+        {
+            var result = Parser.Parser.ParseTitle("Series Title S1E1-8 of 8 1080p WEB-DL");
+            result.Should().NotBeNull();
+            result.SeasonNumber.Should().Be(1);
+            result.FullSeason.Should().BeTrue();
+        }
+
+        [Test]
+        public void should_treat_s02e01_12_of_12_as_full_season()
+        {
+            var result = Parser.Parser.ParseTitle("Series.Title.S02E01-12.of.12.720p.HDTV.x264-GRP");
+            result.Should().NotBeNull();
+            result.SeasonNumber.Should().Be(2);
+            result.FullSeason.Should().BeTrue();
+        }
     }
 }
````
