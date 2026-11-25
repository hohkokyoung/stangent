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

# The ticket: FEAT-8

## Summary

````text
Replace HTML Encoded values in release titles
````

## Description

````text

````

# The acceptance tests

# Acceptance tests for FEAT-8 (written)

No browser level here for this code.

## 1. unit: `NzbDrone.Core.Test.IndexerTests.BasicRssParserFixture.should_replace_html_named_entities_in_title`

- **Shows:** "Replace HTML Encoded values in release titles"
- **Where:** `src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs` line 84: `ParseTitle(rawTitle).Should().Be(expected);`
- **Why this level:** RssParser.ParseResponse decides the title; one class, no storage needed.
- **Fails today with:** "Expected string to be "Tom & Jerry S01E01" with a length of 18, but "Tom &#38; Jerry S01E01" has a length of 22, differs near "#38" (index 5)."

## 2. unit: `NzbDrone.Core.Test.IndexerTests.BasicRssParserFixture.should_replace_html_numeric_entities_in_title`

- **Shows:** "Replace HTML Encoded values in release titles"
- **Where:** `src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs` line 91: `ParseTitle(rawTitle).Should().Be(expected);`
- **Why this level:** Numeric-entity variation of the same parser rule.
- **Fails today with:** "Expected string to be "It's Always Sunny S01E01" with a length of 24, but "It&#x27;s Always Sunny S01E01" has a length of 29, differs near "&#x" (index 2)."

## 3. unit: `NzbDrone.Core.Test.IndexerTests.BasicRssParserFixture.should_decode_title_one_level_only`

- **Shows:** "Replace HTML Encoded values in release titles"
- **Where:** `src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs` line 98: `ParseTitle(rawTitle).Should().Be(expected);`
- **Why this level:** Double-encoded variation: one decode level only, in the same parser rule.
- **Fails today with:** "Expected string to be "Tom &quot;Jerry&quot; S01E01" with a length of 28, but "Tom &#38;quot;Jerry&#38;quot; S01E01" has a length of 36, differs near "#38" (index 5)."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs b/src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs
index b2e171a..6e58af2 100644
--- a/src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs
+++ b/src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs
@@ -58,5 +58,44 @@ public void should_handle_relative_url()
             result.First().CommentUrl.Should().Be("http://my.indexer.com/details/123#comments");
             result.First().DownloadUrl.Should().Be("http://my.indexer.com/getnzb/123.nzb&i=782&r=123");
         }
+
+        private string ParseTitle(string rawTitle)
+        {
+            var xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?><rss version=\"2.0\"><channel><item>" +
+                      "<title><![CDATA[" + rawTitle + "]]></title>" +
+                      "<guid isPermaLink=\"true\">details/123</guid>" +
+                      "<link>http://my.indexer.com/getnzb/123.nzb</link>" +
+                      "<pubDate>Sat, 08 Aug 2015 14:27:16 +0100</pubDate>" +
+                      "<enclosure url=\"http://my.indexer.com/getnzb/123.nzb\" length=\"1230000000\" type=\"application/x-nzb\"/>" +
+                      "</item></channel></rss>";
+
+            var result = Subject.ParseResponse(CreateResponse("http://my.indexer.com/api?q=show", xml));
+
+            result.Should().HaveCount(1);
+
+            return result.First().Title;
+        }
+
+        [TestCase("Tom &amp; Jerry S01E01", "Tom & Jerry S01E01")]
+        [TestCase("Show &quot;Name&quot; S01E01", "Show \"Name\" S01E01")]
+        [TestCase("Show &lt;Name&gt; S01E01", "Show <Name> S01E01")]
+        public void should_replace_html_named_entities_in_title(string rawTitle, string expected)
+        {
+            ParseTitle(rawTitle).Should().Be(expected);
+        }
+
+        [TestCase("It&#39;s Always Sunny S01E01", "It's Always Sunny S01E01")]
+        [TestCase("It&#x27;s Always Sunny S01E01", "It's Always Sunny S01E01")]
+        public void should_replace_html_numeric_entities_in_title(string rawTitle, string expected)
+        {
+            ParseTitle(rawTitle).Should().Be(expected);
+        }
+
+        [TestCase("Tom &amp;amp; Jerry S01E01", "Tom &amp; Jerry S01E01")]
+        [TestCase("Tom &amp;quot;Jerry&amp;quot; S01E01", "Tom &quot;Jerry&quot; S01E01")]
+        public void should_decode_title_one_level_only(string rawTitle, string expected)
+        {
+            ParseTitle(rawTitle).Should().Be(expected);
+        }
     }
 }
````

# Code refused your previous answer

test 3: a change must say what should change

Your previous answer:

```json
{"tests":[{"n":1,"verdict":"keep","why":"Decoding named entities (&amp;, &quot;, &lt;, &gt;) in release titles is the core of the ticket, and the expected decoded titles are the obvious result."},{"n":2,"verdict":"keep","why":"Decimal and hex numeric entities are HTML-encoded values too, and the expected decoded apostrophe is unambiguous."},{"n":3,"verdict":"change","why":"The ticket says nothing about double-encoded titles or limiting decoding to one level, so this test pins a behaviour nobody asked for. Remove it, or replace it with a case the ticket implies, such as a title with no entities staying unchanged."}],"missing":[]}
```
