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

## 1. unit: `NzbDrone.Core.Test.ParserTests.LanguageParserOriginalFixture.should_parse_original_language_in_title`

- **Shows:** "The simplest solution would be to parse "Original" or "ORIG" or similar expressions in release titles in the exact same way as any other language like "ENG" or "ITA"."
- **Where:** `src/NzbDrone.Core.Test/ParserTests/LanguageParserOriginalFixture.cs` line 18: `result.Should().Contain(Language.Original);`
- **Why this level:** LanguageParser.ParseLanguages is a pure parsing rule decided by one class.
- **Fails today with:** "Expected collection {Russian} to contain Original."
- **The only test of this criterion, because:** The one test runs three cases (the ticket's title, a dotted 'Original' title and an 'ORIG' title); together they cover the criterion's variations.

## 2. unit: `NzbDrone.Core.Test.ParserTests.LanguageParserOriginalFixture.should_parse_original_and_explicit_language_in_title`

- **Shows:** "For example, the following release detects only Russian despite clearly stating that the original language (English) is included."
- **Where:** `src/NzbDrone.Core.Test/ParserTests/LanguageParserOriginalFixture.cs` line 26: `result.Should().BeEquivalentTo(new[] { Language.Russian, Language.Original });`
- **Why this level:** The parser's returned language list is a pure rule, checkable at unit level.
- **Fails today with:** "Expected root to be a collection with 2 item(s), but {Russian}" "contains 1 item(s) less than" "{Russian, Original}. With configuration: - Use declared types and members - Compare enums by value - Compare tuples by their properties - Compare anonymous types by their properties - Compare records by their members - Include non-browsable members - Include all non-private properties - Include all"
- **The only test of this criterion, because:** The one test runs two cases (the ticket's example and its ORIG form); both are the same rule.


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ParserTests/LanguageParserOriginalFixture.cs b/src/NzbDrone.Core.Test/ParserTests/LanguageParserOriginalFixture.cs
new file mode 100644
index 0000000..cb42a92
--- /dev/null
+++ b/src/NzbDrone.Core.Test/ParserTests/LanguageParserOriginalFixture.cs
@@ -0,0 +1,29 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Core.Languages;
+using NzbDrone.Core.Parser;
+using NzbDrone.Core.Test.Framework;
+
+namespace NzbDrone.Core.Test.ParserTests
+{
+    [TestFixture]
+    public class LanguageParserOriginalFixture : CoreTest
+    {
+        [TestCase("Beef / S1E1-10 of 10 [2023, HEVC, HDR10, Dolby Vision, WEB-DL 2160p] [Hybrid] 3 XX + Original + RUS")]
+        [TestCase("Title.the.Series.S01.1080p.WEB-DL.Original.RUS.H.264-GROUP")]
+        [TestCase("Title the Series S01 1080p WEB-DL ORIG + RUS")]
+        public void should_parse_original_language_in_title(string postTitle)
+        {
+            var result = LanguageParser.ParseLanguages(postTitle);
+            result.Should().Contain(Language.Original);
+        }
+
+        [TestCase("Beef / S1E1-10 of 10 [2023, HEVC, HDR10, Dolby Vision, WEB-DL 2160p] [Hybrid] 3 XX + Original + RUS")]
+        [TestCase("Title the Series S01 1080p WEB-DL ORIG + RUS")]
+        public void should_parse_original_and_explicit_language_in_title(string postTitle)
+        {
+            var result = LanguageParser.ParseLanguages(postTitle);
+            result.Should().BeEquivalentTo(new[] { Language.Russian, Language.Original });
+        }
+    }
+}
````
