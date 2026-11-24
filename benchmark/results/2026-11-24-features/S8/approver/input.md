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

## 1. unit: `NzbDrone.Core.Test.IndexerTests.BasicRssParserFixture.should_replace_html_encoded_values_in_title`

- **Shows:** "Replace HTML Encoded values in release titles"
- **Where:** `src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs` line 76: `result.First().Title.Should().Be("Law & Order 2015 S01E01 720p HDTV x264-BATV");`
- **Why this level:** RssParser.ParseResponse is a pure parser over a response, so a unit test with an inline RSS item shows it without storage or network.
- **Fails today with:** "but "Law &amp; Order 2015 S01E01 720p HDTV x264-BATV" has a length of 47, differs near "amp""


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs b/src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs
index b2e171a..93b0907 100644
--- a/src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs
+++ b/src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs
@@ -58,5 +58,22 @@ public void should_handle_relative_url()
             result.First().CommentUrl.Should().Be("http://my.indexer.com/details/123#comments");
             result.First().DownloadUrl.Should().Be("http://my.indexer.com/getnzb/123.nzb&i=782&r=123");
         }
+
+        [Test]
+        public void should_replace_html_encoded_values_in_title()
+        {
+            var xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?><rss version=\"2.0\"><channel><item>" +
+                      "<title>Law &amp;amp; Order 2015 S01E01 720p HDTV x264-BATV</title>" +
+                      "<guid>details/456</guid>" +
+                      "<link>http://my.indexer.com/getnzb/456.nzb</link>" +
+                      "<pubDate>Sat, 08 Aug 2015 14:27:16 +0100</pubDate>" +
+                      "<enclosure url=\"http://my.indexer.com/getnzb/456.nzb\" length=\"1230000000\" type=\"application/x-nzb\"/>" +
+                      "</item></channel></rss>";
+
+            var result = Subject.ParseResponse(CreateResponse("http://my.indexer.com/api?q=Law+Order", xml));
+
+            result.Should().HaveCount(1);
+            result.First().Title.Should().Be("Law & Order 2015 S01E01 720p HDTV x264-BATV");
+        }
     }
 }
````
