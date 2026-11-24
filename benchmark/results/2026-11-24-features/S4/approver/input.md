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

## 1. unit: `NzbDrone.Core.Test.ParserTests.LanguageParserFixture.should_parse_original_language_from_title`

- **Shows:** "The simplest solution would be to parse "Original" or "ORIG" or similar expressions in release titles in the exact same way as any other language like "ENG" or "ITA"."
- **Where:** `src/NzbDrone.Core.Test/ParserTests/LanguageParserFixture.cs` line 498: `result.Should().Contain(Language.Original);`
- **Why this level:** ParseLanguages is a pure parsing function, so a unit test shows the rule.
- **Fails today with:** "Expected collection {Russian} to contain Original."

## 2. unit: `NzbDrone.Core.Test.ParserTests.LanguageParserFixture.should_parse_original_and_russian_together`

- **Shows:** "the following release detects only Russian despite clearly stating that the original language (English) is included."
- **Where:** `src/NzbDrone.Core.Test/ParserTests/LanguageParserFixture.cs` line 505: `result.Should().BeEquivalentTo(new[] { Language.Original, Language.Russian });`
- **Why this level:** ParseLanguages is a pure parsing function, so a unit test shows the rule.
- **Fails today with:** "Expected root to be a collection with 2 item(s), but {Russian}" "contains 1 item(s) less than" "{Original, Russian}"


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ParserTests/LanguageParserFixture.cs b/src/NzbDrone.Core.Test/ParserTests/LanguageParserFixture.cs
index cbbe5bf..5ee13c4 100644
--- a/src/NzbDrone.Core.Test/ParserTests/LanguageParserFixture.cs
+++ b/src/NzbDrone.Core.Test/ParserTests/LanguageParserFixture.cs
@@ -489,5 +489,20 @@ public void should_not_parse_false_title(string postTitle)
             subtitleTitleInfo.LanguageTags.Should().BeEmpty();
             subtitleTitleInfo.RawTitle.Should().BeNull();
         }
+
+        [TestCase("Beef / S1E1-10 of 10 [2023, HEVC, HDR10, Dolby Vision, WEB-DL 2160p] [Hybrid] 3 XX + Original + RUS")]
+        [TestCase("Series.Title.S01E01.1080p.WEB-DL.RUS.Original-GROUP")]
+        public void should_parse_original_language_from_title(string postTitle)
+        {
+            var result = LanguageParser.ParseLanguages(postTitle);
+            result.Should().Contain(Language.Original);
+        }
+
+        [Test]
+        public void should_parse_original_and_russian_together()
+        {
+            var result = LanguageParser.ParseLanguages("Beef / S1E1-10 of 10 [2023, HEVC, HDR10, Dolby Vision, WEB-DL 2160p] [Hybrid] 3 XX + Original + RUS");
+            result.Should().BeEquivalentTo(new[] { Language.Original, Language.Russian });
+        }
     }
 }
````
