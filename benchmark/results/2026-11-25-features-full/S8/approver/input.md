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

## 1. unit: `NzbDrone.Core.Test.IndexerTests.BasicRssParserFixture.should_replace_html_encoded_values_in_release_title`

- **Shows:** "Replace HTML Encoded values in release titles"
- **Where:** `src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs` line 81: `ParseTitleFromFeed(titleXml).Should().Be(expected);`
- **Why this level:** RssParser.ParseResponse on an in-memory feed shows the title rule without any endpoint or storage; the unit level is the lowest that can show it.
- **Fails today with:** "Expected string to be "Show & Co 's S01E01" with a length of 19, but "Show &#38; Co &#39;s S01E01" has a length of 27, differs near "#38" (index 6)."

## 2. unit: `NzbDrone.Core.Test.IndexerTests.BasicRssParserFixture.should_not_decode_release_title_twice`

- **Shows:** "Replace HTML Encoded values in release titles"
- **Where:** `src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs` line 87: `ParseTitleFromFeed("<![CDATA[Show &amp;amp; Co]]>").Should().Be("Show &amp; Co");`
- **Why this level:** Same parser rule on a neighbouring input: a title decodes once, not twice, as the developer answered.
- **Fails today with:** "Expected string to be "Show &amp; Co" with a length of 13, but "Show &#38;amp; Co" has a length of 17, differs near "#38" (index 6)."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs b/src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs
index b2e171a..edf572b 100644
--- a/src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs
+++ b/src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs
@@ -58,5 +58,33 @@ public void should_handle_relative_url()
             result.First().CommentUrl.Should().Be("http://my.indexer.com/details/123#comments");
             result.First().DownloadUrl.Should().Be("http://my.indexer.com/getnzb/123.nzb&i=782&r=123");
         }
+
+        private string ParseTitleFromFeed(string titleXml)
+        {
+            var xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><rss version=\"2.0\"><channel><title>Feed</title>" +
+                      "<item><title>" + titleXml + "</title><guid>1</guid><pubDate>Mon, 01 Jan 2024 00:00:00 +0000</pubDate>" +
+                      "<link>http://my.indexer.com/getnzb/1.nzb</link>" +
+                      "<enclosure url=\"http://my.indexer.com/getnzb/1.nzb\" length=\"1000\" type=\"application/x-nzb\" /></item>" +
+                      "</channel></rss>";
+
+            var result = Subject.ParseResponse(CreateResponse("http://my.indexer.com/api?q=x", xml));
+
+            result.Should().HaveCount(1);
+
+            return result.First().Title;
+        }
+
+        [TestCase("<![CDATA[Show &amp; Co &#39;s S01E01]]>", "Show & Co 's S01E01")]
+        [TestCase("<![CDATA[Show &quot;Name&quot; S01E01]]>", "Show \"Name\" S01E01")]
+        public void should_replace_html_encoded_values_in_release_title(string titleXml, string expected)
+        {
+            ParseTitleFromFeed(titleXml).Should().Be(expected);
+        }
+
+        [Test]
+        public void should_not_decode_release_title_twice()
+        {
+            ParseTitleFromFeed("<![CDATA[Show &amp;amp; Co]]>").Should().Be("Show &amp; Co");
+        }
     }
 }
````
